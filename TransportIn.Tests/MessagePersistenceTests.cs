using Bunit;
using TransportIn.Components.Pages;
using TransportIn.Services;
using static TransportIn.Tests.Persistence.FormActions;

namespace TransportIn.Tests.Persistence;

[Collection("PostgreSQL")]
public class MessagePersistenceTests(PostgresDatabase database)
{
    [PostgresFact]
    [Trait("Suite", "Persistence")]
    public void DriverReportForm_SavesReportForManager()
    {
        const string subject = "QA Проблема з вантажем";
        const string body = "QA Синтетичний опис проблеми з вантажем.";
        var draft = OrderPersistenceTests.CreateOrder(database, "QA Замовлення для повідомлення");
        new FleetService(database).AddVehicle(new TransportIn.Models.Vehicle
        {
            BrandModel = "QA для повідомлення",
            LicensePlate = "AA 7399 BP",
            VinCode = "WVWZZZ1JZXW000199",
            BodyType = "Тент",
            CapacityTons = 20,
            VolumeM3 = 80
        });
        var orders = new OrderService(database);
        Assert.Null(orders.AssignVehiclesToOrder(draft.Id, ["AA 7399 BP"]));
        Assert.Null(orders.AssignDriverToVehicle(draft.Id, "AA 7399 BP", PostgresDatabase.DriverName));

        using var ui = database.OpenSession(PostgresDatabase.DriverLogin);
        var form = ui.RenderComponent<DriverDashboard>();
        form.FindAll(".problem-type-btn").Single(button => button.TextContent.Contains("Клієнт / вантаж")).Click();
        form.Fill("Коротко опишіть проблему", subject);
        form.Fill("Детально опишіть ситуацію, місце, обставини...", body);
        form.ClickButton("Надіслати диспетчеру");
        Assert.Contains("успішно надіслано", form.Markup);

        using var db = database.CreateDbContext();
        var report = Assert.Single(db.DriverReports.Where(report =>
            report.OrderId == draft.Id && report.Description == subject + "\n" + body));
        Assert.Equal(DriverReportService.TypeManager, report.ReportType);
        Assert.Equal(db.Employees.Single(e => e.FullName == PostgresDatabase.DriverName).Id, report.DriverId);
    }

    [PostgresFact]
    [Trait("Suite", "Persistence")]
    public void ManagerReplyForm_SavesTheReplyOutsideTheComponent()
    {
        const string subject = "QA Запит про вантаж";
        const string reply = "QA Підтверджую отримання повідомлення.";
        using var db = database.CreateDbContext();
        var driverId = db.Employees.Single(e => e.FullName == PostgresDatabase.DriverName).Id;
        Assert.True(new DriverReportService(database).Send(driverId, null, "manager", subject, "Опис тестового запиту."));
        var reportId = db.DriverReports.Single(report =>
            report.DriverId == driverId && report.Description.StartsWith(subject + "\n")).Id;
        using var ui = database.OpenSession("qa_fixture_manager");
        var form = ui.RenderComponent<ManagerDashboard>();
        form.FindAll(".msg-row").Single(row => row.QuerySelector(".msg-preview")?.TextContent == subject).Click();
        form.ClickButton("Відповісти");
        form.Field("Ваша відповідь...").Input(reply);
        form.ClickButton("Надіслати");
        form.WaitForAssertion(() => Assert.Contains(reply, form.Markup));

        using var savedDb = database.CreateDbContext();
        var notification = Assert.Single(savedDb.Notifications.Where(n =>
            n.EmployeeId == driverId && n.NotificationType == $"ReportReply:{reportId}"));
        Assert.Equal(reply, notification.Message);
    }
}
