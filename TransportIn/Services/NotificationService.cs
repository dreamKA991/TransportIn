
using Microsoft.EntityFrameworkCore;
using TransportIn.Data;
using TransportIn.Data.Entities;

namespace TransportIn.Services;

public class NotificationService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    // ID ролей із таблиці Roles
    private const int AdminRoleId = 1;
    private const int ManagerRoleId = 2;

    public NotificationService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    // Збереження повідомлення від водія
    public async Task SendDriverReportAsync(
      int? driverEmployeeId,
      string category,
      string subject,
      string body)
    {
        if (driverEmployeeId == null)
            throw new InvalidOperationException("Не визначено працівника-водія.");

        await using var db = await _contextFactory.CreateDbContextAsync();

        var driver = await db.Employees
            .FirstOrDefaultAsync(e => e.Id == driverEmployeeId.Value);

        if (driver == null)
            throw new InvalidOperationException("Водія не знайдено.");

        int recipientRole = category == "admin" ? 1 :
                            category == "manager" ? 2 :
                            throw new ArgumentException("Невідома категорія.");

        var recipients = await db.Users
            .Where(u => u.Role == recipientRole)
            .ToListAsync();

        if (recipients.Count == 0)
            throw new InvalidOperationException("Отримувачів не знайдено.");

        foreach (var recipient in recipients)
        {
            db.Notifications.Add(new Notification
            {
                UserId = recipient.Id,
                EmployeeId = null,
                Title = subject,
                Message = $"Повідомлення від водія {driver.FullName}:\n{body}",
                NotificationType = category == "admin"
                    ? "DriverReport_Admin"
                    : "DriverReport_Manager",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync();
    }

    // Отримання повідомлень конкретного працівника
    public async Task<List<Notification>> GetForUserAsync(int userId)
    {
        await using var db = await _contextFactory.CreateDbContextAsync();

        return await db.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync();
    }
}
