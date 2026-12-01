using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using TransportIn.Components.Pages;
using TransportIn.Services;
using static TransportIn.Tests.Persistence.FormActions;

namespace TransportIn.Tests.Persistence;

[Collection("PostgreSQL")]
public class AdminPersistenceTests(PostgresDatabase database)
{
    [PostgresFact]
    [Trait("Suite", "Persistence")]
    public async Task VehicleForm_SavesCoreFields()
    {
        using var ui = database.OpenSession("qa_fixture_admin");
        var form = RenderAdmin(ui);
        await FillVehicleAsync(form, "AA 7310 BP", "WVWZZZ1JZXW000101");
        await form.ClickButtonAsync("Додати авто");

        using var db = database.CreateDbContext();
        var vehicle = db.Vehicles.AsNoTracking().Single(v => v.LicensePlate == "AA 7310 BP");
        CheckSavedFields(
            ("марка і модель", vehicle.BrandModel == "QA Volvo"),
            ("держномер", vehicle.LicensePlate == "AA 7310 BP"),
            ("VIN", vehicle.VinCode == "WVWZZZ1JZXW000101"),
            ("тип кузова", vehicle.BodyType == "Ізотерм"),
            ("водій", vehicle.AssignedDriver == PostgresDatabase.DriverName),
            ("вантажопідйомність", vehicle.CapacityTons == 15.5),
            ("об’єм", vehicle.VolumeM3 == 81),
            ("холодильне обладнання", vehicle.HasRefrigerator));
    }

    [PostgresFact("додаткові поля авто не зберігаються")]
    [Trait("Suite", "Persistence")]
    [Trait("KnownGap", "true")]
    public async Task VehicleForm_SavesDimensionsEquipmentScheduleAndDocuments()
    {
        using var ui = database.OpenSession("qa_fixture_admin");
        var form = RenderAdmin(ui);
        await FillVehicleAsync(form, "AA 7311 BP", "WVWZZZ1JZXW000102");
        await form.ClickButtonAsync("Документи");
        await form.FillAsync("CXX 123456", "AAA 654321");
        await form.FillAsync("12345-02123-26", "QA-INSPECT-1");
        await form.FillAsync("ДД.ММ.РРРР", "01.12.2030");
        await form.FillAsync("№ 1234/Л", "QA-LICENSE-1");
        await form.SelectWithOption("Недійсна").ChangeValueAsync("Недійсна");
        await form.FillAsync("Серія/номер поліса", "QA-INSURANCE-1");
        await form.ClickButtonAsync("Додати авто");

        using var db = database.CreateDbContext();
        var vehicle = db.Vehicles.AsNoTracking()
            .Include(v => v.VehicleDocuments).Include(v => v.VehicleEquipments)
            .Single(v => v.LicensePlate == "AA 7311 BP");
        var driverId = db.Employees.Single(e => e.FullName == PostgresDatabase.DriverName).Id;
        var docs = vehicle.VehicleDocuments;
        CheckSavedFields(
            ("графік водія", db.DriverSchedules.Any(s => s.EmployeeId == driverId && s.ShiftType == "Вечірній")),
            ("зовнішня довжина", vehicle.ExteriorLengthMeters == 12.5),
            ("зовнішня ширина", vehicle.ExteriorWidthMeters == 2.5),
            ("зовнішня висота", vehicle.ExteriorHeightMeters == 3.9),
            ("внутрішня довжина", vehicle.InteriorLengthMeters == 12.1),
            ("внутрішня ширина", vehicle.InteriorWidthMeters == 2.4),
            ("внутрішня висота", vehicle.InteriorHeightMeters == 2.6),
            ("власна маса", vehicle.EmptyWeightKg == 7100),
            ("допустима маса", vehicle.MaxGrossWeightKg == 38000),
            ("ремені кріплення", vehicle.VehicleEquipments.Any(e => e.Name.Contains("ремен", StringComparison.OrdinalIgnoreCase))),
            ("техпаспорт", docs.Any(d => d.DocumentNumber == "AAA 654321")),
            ("номер техогляду", docs.Any(d => d.DocumentNumber == "QA-INSPECT-1")),
            ("дата техогляду", docs.Any(d => d.DocumentNumber == "QA-INSPECT-1" &&
                (d.IssueDate == new DateOnly(2030, 12, 1) || d.ExpiryDate == new DateOnly(2030, 12, 1)))),
            ("номер ліцензії", docs.Any(d => d.DocumentNumber == "QA-LICENSE-1")),
            ("статус ліцензії", docs.Any(d => d.DocumentNumber == "QA-LICENSE-1" && d.Status == "Недійсна")),
            ("страховка", docs.Any(d => d.DocumentNumber == "QA-INSURANCE-1")));
    }

    [PostgresFact]
    [Trait("Suite", "Persistence")]
    public async Task VehicleEdit_SavesTheChangePromisedByTheUi()
    {
        const string plate = "AA 7312 BP";
        new FleetService(database).AddVehicle(new TransportIn.Models.Vehicle
        {
            BrandModel = "QA before",
            LicensePlate = plate,
            VinCode = "WVWZZZ1JZXW000103",
            BodyType = "Тент",
            CapacityTons = 10,
            VolumeM3 = 50
        });
        using var ui = database.OpenSession("qa_fixture_admin");
        var form = RenderAdmin(ui);
        await form.FindAll("tr").Single(row => row.TextContent.Contains(plate)).QuerySelector("button[title='Редагувати']")!.ClickAsync(new MouseEventArgs());
        await form.FillAsync("Volvo FH16", "QA after");
        await form.ClickButtonAsync("Зберегти зміни");
        Assert.Contains("оновлено", form.Markup);

        using var db = database.CreateDbContext();
        CheckSavedFields(("марка і модель", db.Vehicles.Single(v => v.LicensePlate == plate).BrandModel == "QA after"));
    }

    [PostgresFact]
    [Trait("Suite", "Persistence")]
    public async Task EmployeeForm_SavesProfileAndHashedCredentials()
    {
        using var ui = database.OpenSession("qa_fixture_admin");
        var form = RenderAdmin(ui);
        await FillEmployeeAsync(form, "qa_staff_core", "0500000911", 1);
        await form.ClickButtonAsync("Додати працівника");

        using var db = database.CreateDbContext();
        var user = db.Users.AsNoTracking().Include(u => u.EmployeeNavigation)
            .Include(u => u.RoleNavigation).Single(u => u.Username == "qa_staff_core");
        var employee = Assert.IsType<TransportIn.Data.Entities.Employee>(user.EmployeeNavigation);
        CheckSavedFields(
            ("ПІБ", employee.FullName == "Тестенко Олена QA"),
            ("роль", employee.Role == "Водій" && user.RoleNavigation.Name == "Водій"),
            ("телефон", employee.Phone == "0500000911"),
            ("email", employee.Email == "qa_staff_core@example.test"),
            ("адреса", employee.Address == "Хрещатик 1"),
            ("категорії посвідчення", employee.LicenseCategory == "CE"),
            ("строк медкнижки", employee.MedicalCertExpiry == "01.12.2030"),
            ("хеш пароля", user.PasswordHash != "Synthetic-QA-2026!" &&
                PasswordHasher.Verify("Synthetic-QA-2026!", user.PasswordHash)));
    }

    [PostgresFact]
    [Trait("Suite", "Persistence")]
    public async Task EmployeeForm_SavesTaxIdAndEnteredDocuments()
    {
        using var ui = database.OpenSession("qa_fixture_admin");
        var form = RenderAdmin(ui);
        await FillEmployeeAsync(form, "qa_staff_docs", "0500000912", 2);
        await form.ClickButtonAsync("Додати працівника");

        using var db = database.CreateDbContext();
        var employee = db.Users.Include(u => u.EmployeeNavigation!).ThenInclude(e => e.EmployeeDocuments)
            .Single(u => u.Username == "qa_staff_docs").EmployeeNavigation!;
        var docs = employee.EmployeeDocuments;
        CheckSavedFields(
            ("РНОКПП", employee.TaxId == "3012345672"),
            ("номер ID-картки", docs.Any(d => d.DocumentNumber == "987654322")),
            ("УНЗР", docs.Any(d => d.UniqueRecordNumber == "19900101-12342")),
            ("тип і номер трудової", docs.Any(d => d.DocumentNumber.Contains("7654321"))),
            ("серія диплома", docs.Any(d => d.DocumentNumber.Contains("654321") || d.DocumentSeries == "ВК")),
            ("заклад освіти", docs.Any(d => d.InstitutionName == "QA Університет")),
            ("рік закінчення", docs.Any(d => d.GraduationYear == 2021)),
            ("номер медкнижки", docs.Any(d => d.DocumentNumber == "QA-MED-01")),
            ("номер посвідчення водія", docs.Any(d => d.DocumentNumber.Contains("654322"))),
            ("строк посвідчення", docs.Any(d => d.DocumentNumber.Contains("654322") &&
                d.ExpiryDate.HasValue && d.ExpiryDate.Value.Date == new DateTime(2031, 12, 1))),
            ("військовий документ", docs.Any(d => d.DocumentNumber.Contains("654323"))),
            ("ВУС", docs.Any(d => d.MilitarySpecialtyCode == "837")),
            ("звання", docs.Any(d => d.MilitaryRank == "Солдат")));
    }

    [PostgresFact]
    [Trait("Suite", "Persistence")]
    public async Task EmployeeEdit_SavesTheChangePromisedByTheUi()
    {
        var employee = new Employee
        {
            FullName = "Тестенко Працівник",
            Role = "Водій",
            Phone = "0500000913",
            LicenseCategory = "C",
            MedicalCertExpiry = "01.12.2030"
        };
        new EmployeeService(database).AddEmployee(employee);
        using var ui = database.OpenSession("qa_fixture_admin");
        var form = RenderAdmin(ui);
        await form.FindAll("tr").Single(row => row.TextContent.Contains(employee.Phone))
            .QuerySelector("button[title='Редагувати']")!.ClickAsync(new MouseEventArgs());
        await form.FillAsync("Іванов", "Оновлено");
        await form.ClickButtonAsync("Зберегти зміни");
        Assert.Contains("оновлено", form.Markup);

        using var db = database.CreateDbContext();
        CheckSavedFields(("нове прізвище", db.Employees.Single(e => e.Id == employee.Id)
            .FullName.StartsWith("Оновлено", StringComparison.Ordinal)));
    }

    [PostgresFact]
    [Trait("Suite", "Persistence")]
    public async Task ExpertRuleForm_SavesAllFourFields()
    {
        using var ui = database.OpenSession("qa_fixture_admin");
        var form = RenderAdmin(ui);
        await form.FillAsync("Повітряна тривога", "QA Снігопад");
        await form.FillAsync("Тривога в регіоні", "QA ТЗ у дорозі");
        await form.FillAsync("Зупинити рух", "QA Повідомити менеджера");
        await form.SelectWithOption("Середній").ChangeValueAsync("Середній");
        await form.ClickButtonAsync("Додати");

        using var db = database.CreateDbContext();
        var rule = db.ExpertRules.Single(r => r.ThreatType == "QA Снігопад");
        CheckSavedFields(
            ("умова", rule.Condition == "QA ТЗ у дорозі"),
            ("рекомендація", rule.ActionRecommendation == "QA Повідомити менеджера"),
            ("пріоритет", rule.Priority == "Середній"));
    }

    [PostgresFact]
    [Trait("Suite", "Persistence")]
    public async Task RoadEventForm_SavesAddressAndEventType()
    {
        using var ui = database.OpenSession("qa_fixture_admin");
        var form = RenderAdmin(ui);
        await form.SelectWithOption("Ремонт дороги").ChangeValueAsync("Ремонт дороги");
        await form.Field("Місце події").InputAsync(new ChangeEventArgs { Value = "QA Вулиця 103" });
        await form.ClickButtonAsync("Додати подію");
        form.WaitForAssertion(() => Assert.Contains("QA Вулиця 103", form.Markup));

        using var db = database.CreateDbContext();
        CheckSavedFields(("адреса і тип дорожньої події", db.RoadEvents
            .Any(e => e.Address == "QA Вулиця 103" && e.EventType == "Ремонт дороги")));
    }

    private static IRenderedComponent<AdminDashboard> RenderAdmin(TestContext ui)
    {
        var form = ui.RenderComponent<AdminDashboard>();
        form.WaitForAssertion(() =>
            Assert.Contains(form.FindAll(".road-event-row"),
                row => row.TextContent.Contains(PostgresDatabase.InitialRoadEventAddress)), TimeSpan.FromSeconds(5));
        return form;
    }

    private static async Task FillVehicleAsync(IRenderedFragment form, string plate, string vin)
    {
        await form.FillAsync("Volvo FH16", "QA Volvo");
        await form.FillAsync("AA 1234 BP", plate);
        await form.FillAsync("1YVBR12E34567890X", vin);
        await form.SelectWithOption("Ізотерм").ChangeValueAsync("Ізотерм");
        await form.SelectWithOption(PostgresDatabase.DriverName).ChangeValueAsync(PostgresDatabase.DriverName);
        await form.SelectWithOption("Вечірній").ChangeValueAsync("Вечірній");
        await form.ClickButtonAsync("Габарити та маси");
        await form.FillAsync("13.6", "12.5");
        await form.FillAsync("2.55", "2.5");
        await form.FillAsync("4.0", "3.9");
        await form.FillAsync("13.62", "12.1");
        await form.FillAsync("2.48", "2.4");
        await form.FillAsync("2.70", "2.6");
        await form.FillAsync("22", "15.5");
        await form.FillAsync("86", "81");
        await form.FillAsync("7500", "7100");
        await form.FillAsync("40000", "38000");
        await form.FindAll("label.form-check-modern").Single(label => label.TextContent.Contains("холодильного обладнання"))
            .QuerySelector("input")!.ChangeValueAsync(true);
        await form.FindAll("label.form-check-modern").Single(label => label.TextContent.Contains("Ремені кріплення"))
            .QuerySelector("input")!.ChangeValueAsync(true);
    }

    private static async Task FillEmployeeAsync(IRenderedFragment form, string login, string phone, int sample)
    {
        await form.FillAsync("Іванов", "Тестенко");
        await form.FillAsync("Іван", "Олена");
        await form.FillAsync("Іванович", "QA");
        await form.SelectWithOption("Водій").ChangeValueAsync("Водій");
        await form.FillAsync("ivanov_i", login);
        await form.FillAsync("••••••", "Synthetic-QA-2026!");
        await form.FillAsync("0501234567", phone);
        await form.FillAsync("name@gmail.com", $"{login}@example.test");
        await form.FillAsync("Хрещатик 1", $"Хрещатик {sample}");
        await form.ClickButtonAsync("Паспорт і податки");
        await form.SelectWithOption("ID-картка").ChangeValueAsync("ID-картка");
        await form.FillAsync("АН 123456 або 123456789", $"98765432{sample}");
        await form.FillAsync("19900101-12345", $"19900101-1234{sample}");
        await form.FillAsync("3012345678", $"301234567{sample}");
        await form.ClickButtonAsync("Трудова / навчання");
        await form.SelectWithOption("Електронна").ChangeValueAsync("Електронна");
        await form.FillAsync("БТ 7654321", "БТ 7654321");
        await form.FillAsync("ВК 123456", "ВК 654321");
        await form.FillAsync("КНУТЕУ", "QA Університет");
        await form.FillAsync("2020", "2021");
        await form.ClickButtonAsync("Медичні / водійські");
        await form.FillAsync("1234", "QA-MED-01");
        await form.FillAsync("ДД.ММ.РРРР", "01.12.2030");
        await form.FillAsync("ABC 123456", $"AAA 65432{sample}");
        await form.FillAsync("C, CE", "CE");
        await form.FillAsync("ДД.ММ.РРРР", "01.12.2031", 1);
        await form.ClickButtonAsync("Військові");
        await form.FillAsync("ВО 123456", "ВО 654323");
        await form.FillAsync("837", "837");
        await form.FillAsync("Солдат", "Солдат");
    }
}

[CollectionDefinition("PostgreSQL")]
public class PostgresCollection : ICollectionFixture<PostgresDatabase>;
