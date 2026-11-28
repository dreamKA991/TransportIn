
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TransportIn.Data;
using TransportIn.Models;

namespace TransportIn.Services
{
    public class FleetService
    {
        private readonly IDbContextFactory<AppDbContext> _contextFactory;

        public FleetService(IDbContextFactory<AppDbContext> contextFactory)
        {
            _contextFactory = contextFactory;
        }

        public event Action? OnChange;

        public List<Vehicle> GetAllVehicles()
        {
            using var context = _contextFactory.CreateDbContext();

            return context.Vehicles
                .AsNoTracking()
                .Where(v => v.Status != "Неактивний")
                .Select(v => new Vehicle
                {
                    Id = v.Id,
                    BrandModel = v.BrandModel,
                    LicensePlate = v.LicensePlate,
                    VinCode = v.VinCode,
                    BodyType = v.BodyType,
                    CapacityTons = v.CapacityTons,
                    VolumeM3 = v.VolumeM3,
                    HasRefrigerator = v.HasRefrigerator,
                    AssignedDriver = v.AssignedDriver,
                    Status = v.Status,
                    Lat = v.Lat,
                    Lng = v.Lng
                })
                .ToList();
        }

        public async Task<List<Vehicle>> GetAllVehiclesAsync()
        {
            await using var context =
                await _contextFactory.CreateDbContextAsync();

            return await context.Vehicles
                .AsNoTracking()
                .Select(v => new Vehicle
                {
                    Id = v.Id,
                    BrandModel = v.BrandModel,
                    LicensePlate = v.LicensePlate,
                    VinCode = v.VinCode,
                    BodyType = v.BodyType,
                    CapacityTons = v.CapacityTons,
                    VolumeM3 = v.VolumeM3,
                    HasRefrigerator = v.HasRefrigerator,
                    AssignedDriver = v.AssignedDriver,
                    Status = v.Status,
                    Lat = v.Lat,
                    Lng = v.Lng
                })
                .ToListAsync();
        }

        public void AddVehicle(Vehicle vehicle)
        {
            using var context = _contextFactory.CreateDbContext();

            var dbVehicle = new TransportIn.Data.Entities.Vehicle
            {
                BrandModel = vehicle.BrandModel,
                LicensePlate = vehicle.LicensePlate,
                VinCode = vehicle.VinCode,
                BodyType = vehicle.BodyType,
                CapacityTons = vehicle.CapacityTons,
                VolumeM3 = vehicle.VolumeM3,
                HasRefrigerator = vehicle.HasRefrigerator,
                AssignedDriver = vehicle.AssignedDriver,
                Status = vehicle.Status,
                Lat = vehicle.Lat,
                Lng = vehicle.Lng
            };

            context.Vehicles.Add(dbVehicle);
            context.SaveChanges();

            vehicle.Id = dbVehicle.Id;

            NotifyStateChanged();
        }

        public void UpdateVehicle(Vehicle vehicle)
        {
            using var context = _contextFactory.CreateDbContext();

            var dbVehicle = context.Vehicles
                .FirstOrDefault(v => v.Id == vehicle.Id);

            if (dbVehicle == null)
                throw new InvalidOperationException("Автомобіль не знайдено.");

            dbVehicle.BrandModel = vehicle.BrandModel;
            dbVehicle.LicensePlate = vehicle.LicensePlate;
            dbVehicle.VinCode = vehicle.VinCode;
            dbVehicle.BodyType = vehicle.BodyType;
            dbVehicle.CapacityTons = vehicle.CapacityTons;
            dbVehicle.VolumeM3 = vehicle.VolumeM3;
            dbVehicle.HasRefrigerator = vehicle.HasRefrigerator;
            dbVehicle.AssignedDriver = vehicle.AssignedDriver;

            context.SaveChanges();

            NotifyStateChanged();
        }

        public void DeleteVehicle(int id)
        {
            using var context = _contextFactory.CreateDbContext();

            var vehicle = context.Vehicles
                .FirstOrDefault(v => v.Id == id);

            if (vehicle == null)
                throw new Exception("Автомобіль не знайдено.");

            // Не удаляем физически, чтобы сохранить историю заказов
            vehicle.Status = "Неактивний";

            context.SaveChanges();

            NotifyStateChanged();
        }

        private void NotifyStateChanged()
        {
            OnChange?.Invoke();
        }
    }
}
