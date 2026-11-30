using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using TransportIn.Data;
using TransportIn.Data.Entities;

namespace TransportIn.Services
{
    public record Bridge(string Name, double Lat, double Lng,
    double ALat = 0, double ALng = 0, double BLat = 0, double BLng = 0)
    {
        // [lat, lng] центру мосту; якщо задано береги: ще A (правий берег) і B (лівий берег)
        public double[] ToVia() => ALat == 0
            ? new[] { Lat, Lng }
            : new[] { Lat, Lng, ALat, ALng, BLat, BLng };
    }

    // Зона загрози на карті: danger блокує проїзд (маршрут її обходить), warning лише сповільнює рух
    public class ThreatZoneInfo
    {
        public int Id { get; set; }
        public string Title { get; set; } = "";
        public double Lat { get; set; }
        public double Lng { get; set; }
        public double Radius { get; set; }
        public string Level { get; set; } = "danger";
    }

    // Обмеження руху зберігаються в таблиці RoadRestrictions, тому не губляться при перезапуску застосунку
    public class EmergencyService
    {
        public const string BridgesEmergency = "Перекриття мостів";
        public const double BridgeRadius = 150; // метрів: зона навколо закритого мосту

        private const string BridgeType = "Міст закрито";
        private const string ZonePrefix = "Зона ";   // "Зона danger" / "Зона warning"
        private const string ModeType = "Режим тривоги";
        private const string NormalMode = "Нормальний режим";

        // УВАГА: координати ПРИБЛИЗНІ

        public static readonly IReadOnlyList<Bridge> Bridges = new List<Bridge>
        {
            new("Північний міст",                 50.4906, 30.5358),
            new("Подільсько-Воскресенський міст", 50.4717, 30.5444),
            new("Міст Метро",                     50.4428, 30.5650),
            new("Міст Патона",                    50.4272, 30.5819),
            new("Дарницький міст",                50.4161, 30.5864),
            new("Південний міст",                 50.3948, 30.5881),
        };

        private readonly IDbContextFactory<AppDbContext> _contextFactory;
        private string _currentEmergency = NormalMode;
        private readonly object _lock = new();
        private readonly HashSet<string> _closedBridges = new();

        // Зони загроз спільні для всіх сесій (адмін, менеджер, водії), тому перебудова маршрутів однакова всюди
        private readonly List<ThreatZoneInfo> _zones = new();
        public event Action? OnChange;

        public EmergencyService(IDbContextFactory<AppDbContext> contextFactory)
        {
            _contextFactory = contextFactory;
            LoadFromDb();
        }

        // ===== Завантаження стану з БД при старті =====
        private void LoadFromDb()
        {
            using var db = _contextFactory.CreateDbContext();

            // Одноразово додаємо стартові зони, якщо зон у БД ще ніколи не було
            if (!db.RoadRestrictions.Any(r => r.RestrictionType.StartsWith(ZonePrefix)))
            {
                db.RoadRestrictions.AddRange(
                    NewZoneRow("ДТП, Оболонський проспект", 50.4990, 30.4985, 300, "danger"),
                    NewZoneRow("Обмеження руху, Хрещатик", 50.4475, 30.5226, 350, "warning"));
                db.SaveChanges();
            }

            var rows = db.RoadRestrictions.AsNoTracking().Where(r => r.IsActive).ToList();

            lock (_lock)
            {
                var mode = rows.FirstOrDefault(r => r.RestrictionType == ModeType);
                _currentEmergency = mode?.Description ?? NormalMode;

                foreach (var r in rows.Where(r => r.RestrictionType == BridgeType))
                    _closedBridges.Add(r.Description);

                foreach (var r in rows.Where(r => r.RestrictionType.StartsWith(ZonePrefix)))
                {
                    _zones.Add(new ThreatZoneInfo
                    {
                        Id = r.Id,
                        Title = r.Description,
                        Lat = r.Latitude ?? 0,
                        Lng = r.Longitude ?? 0,
                        Radius = ParseRadius(r.Address),
                        Level = r.RestrictionType.Substring(ZonePrefix.Length)
                    });
                }
            }
        }

        private static RoadRestriction NewZoneRow(string title, double lat, double lng, double radius, string level) => new()
        {
            RestrictionType = ZonePrefix + level,
            Description = title,
            Address = "radius:" + radius.ToString(CultureInfo.InvariantCulture),
            Latitude = lat,
            Longitude = lng,
            StartedAt = DateTime.UtcNow,
            IsActive = true
        };

        private static double ParseRadius(string? address)
        {
            if (address != null && address.StartsWith("radius:")
                && double.TryParse(address.Substring(7), NumberStyles.Float, CultureInfo.InvariantCulture, out var r))
                return r;
            return 300;
        }

        // ===== Збереження змін у БД =====
        private void SaveMode(string mode)
        {
            using var db = _contextFactory.CreateDbContext();
            var row = db.RoadRestrictions.FirstOrDefault(r => r.RestrictionType == ModeType);
            if (row == null)
            {
                db.RoadRestrictions.Add(new RoadRestriction
                {
                    RestrictionType = ModeType,
                    Description = mode,
                    Address = "",
                    StartedAt = DateTime.UtcNow,
                    IsActive = true
                });
            }
            else
            {
                row.Description = mode;
                row.StartedAt = DateTime.UtcNow;
                row.IsActive = true;
            }
            db.SaveChanges();
        }

        private void SaveBridge(string name, bool closed)
        {
            using var db = _contextFactory.CreateDbContext();
            var row = db.RoadRestrictions.FirstOrDefault(r =>
                r.RestrictionType == BridgeType && r.Description == name && r.IsActive);

            if (closed && row == null)
            {
                db.RoadRestrictions.Add(new RoadRestriction
                {
                    RestrictionType = BridgeType,
                    Description = name,
                    Address = name,
                    StartedAt = DateTime.UtcNow,
                    IsActive = true
                });
            }
            else if (!closed && row != null)
            {
                row.IsActive = false;
                row.EndedAt = DateTime.UtcNow;
            }
            db.SaveChanges();
        }

        public string CurrentEmergency
        {
            get => _currentEmergency;
            set
            {
                if (_currentEmergency == value) return;
                var was = _currentEmergency;
                _currentEmergency = value;
                SaveMode(value);
                lock (_lock)
                {
                    if (value == BridgesEmergency)
                    {
                        foreach (var b in Bridges)
                            if (_closedBridges.Add(b.Name)) SaveBridge(b.Name, true);
                    }
                    else if (was == BridgesEmergency)
                    {
                        foreach (var name in _closedBridges.ToList())
                            SaveBridge(name, false);
                        _closedBridges.Clear();
                    }
                }
                NotifyStateChanged();
            }
        }

        public void SetEmergency(string emergencyType)
        {
            CurrentEmergency = emergencyType;
            NotifyStateChanged();
        }

        public bool IsBridgeClosed(string name) { lock (_lock) return _closedBridges.Contains(name); }
        public List<Bridge> GetClosedBridges() { lock (_lock) return Bridges.Where(b => _closedBridges.Contains(b.Name)).ToList(); }
        public List<Bridge> GetOpenBridges() { lock (_lock) return Bridges.Where(b => !_closedBridges.Contains(b.Name)).ToList(); }

        public void SetBridgeClosed(string name, bool closed)
        {
            bool changed;
            lock (_lock) changed = closed ? _closedBridges.Add(name) : _closedBridges.Remove(name);
            if (changed)
            {
                SaveBridge(name, closed);
                NotifyStateChanged();
            }
        }

        public List<ThreatZoneInfo> GetZones()
        {
            lock (_lock)
                return _zones.Select(z => new ThreatZoneInfo
                {
                    Id = z.Id,
                    Title = z.Title,
                    Lat = z.Lat,
                    Lng = z.Lng,
                    Radius = z.Radius,
                    Level = z.Level
                }).ToList();
        }

        public ThreatZoneInfo AddZone(string title, double lat, double lng, double radius, string level)
        {
            // Спершу пишемо в БД, щоб отримати постійний Id
            var row = NewZoneRow(title, lat, lng, radius, level);
            using (var db = _contextFactory.CreateDbContext())
            {
                db.RoadRestrictions.Add(row);
                db.SaveChanges();
            }

            var zone = new ThreatZoneInfo { Id = row.Id, Title = title, Lat = lat, Lng = lng, Radius = radius, Level = level };
            lock (_lock) _zones.Add(zone);
            NotifyStateChanged();
            return zone;
        }

        public void RemoveZone(int id)
        {
            bool removed;
            lock (_lock) removed = _zones.RemoveAll(z => z.Id == id) > 0;
            if (removed)
            {
                using (var db = _contextFactory.CreateDbContext())
                {
                    var row = db.RoadRestrictions.FirstOrDefault(r => r.Id == id);
                    if (row != null)
                    {
                        row.IsActive = false;
                        row.EndedAt = DateTime.UtcNow;
                        db.SaveChanges();
                    }
                }
                NotifyStateChanged();
            }
        }

        private void NotifyStateChanged()
        {
            // Безпечний виклик події для Blazor Server
            Task.Run(() => OnChange?.Invoke());
        }
    }
}