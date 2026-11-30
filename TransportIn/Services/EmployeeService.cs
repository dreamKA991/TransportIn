using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TransportIn.Data;

// Отличаем сущность PostgreSQL от модели для интерфейса
using EmployeeEntity = TransportIn.Data.Entities.Employee;
using DocEntity = TransportIn.Data.Entities.EmployeeDocument;
namespace TransportIn.Services
{
    // Модель для отображения сотрудников на странице
    public class Employee
    {
        public int Id { get; set; }
        public string FullName { get; set; } = "";
        public string Role { get; set; } = "Водій";
        public string Phone { get; set; } = "";
        public string LicenseCategory { get; set; } = "C, CE";
        public string MedicalCertExpiry { get; set; } = "";
        public bool IsActive { get; set; } = true;

        // Дані для входу в систему (необов'язкові: без логіна обліковий запис не створюється)
        public string Login { get; set; } = "";
        public string Password { get; set; } = "";
        public string Email { get; set; } = "";
    }

    // Додаткові дані працівника з вкладок форми (зберігаються в Employees і EmployeeDocuments)
    public class EmployeeDetails
    {
        public string LastName { get; set; } = "";
        public string FirstName { get; set; } = "";
        public string MiddleName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Login { get; set; } = "";

        public string PassportType { get; set; } = "Книжка";
        public string PassportNo { get; set; } = "";
        public string Unzr { get; set; } = "";
        public string Ipn { get; set; } = "";

        public string LaborBookType { get; set; } = "Паперова";
        public string LaborBookNo { get; set; } = "";
        public string DiplomaNo { get; set; } = "";
        public string EducationPlace { get; set; } = "";
        public string EducationYear { get; set; } = "";

        public string MedNo { get; set; } = "";
        public string DriverLicenseNo { get; set; } = "";
        public string LicenseExpiry { get; set; } = "";

        public string MilitaryDocNo { get; set; } = "";
        public string Vus { get; set; } = "";
        public string MilitaryRank { get; set; } = "";
        public string Address { get; set; } = "";
    }

    // Коди типів документів у EmployeeDocuments.DocumentType
    public static class EmployeeDocTypes
    {
        public const int Passport = 1;
        public const int LaborBook = 2;
        public const int Diploma = 3;
        public const int MedicalBook = 4;
        public const int DriverLicense = 5;
        public const int Military = 6;
    }
    public class EmployeeService
    {
        private static DateTime? ParseDate(string? s) =>
    DateTime.TryParseExact((s ?? "").Trim(), "dd.MM.yyyy", null,
        System.Globalization.DateTimeStyles.None, out var d)
        ? DateTime.SpecifyKind(d, DateTimeKind.Utc)
        : null;

        private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        // Дублікати: пошта, ІПН, паспорт, водійське посвідчення (selfId = 0 для нового працівника)
        private static void CheckDuplicates(AppDbContext db, int selfId, string? email, EmployeeDetails d)
        {
            var mail = (email ?? "").Trim().ToLower();
            if (mail.Length > 0 && db.Employees.Any(x => x.Id != selfId && x.Email.ToLower() == mail))
                throw new InvalidOperationException("Працівник з такою електронною поштою вже існує.");

            var ipn = d.Ipn.Trim();
            if (ipn.Length > 0 && db.Employees.Any(x => x.Id != selfId && x.TaxId == ipn))
                throw new InvalidOperationException("Працівник з таким РНОКПП (ІПН) вже існує.");

            var passport = d.PassportNo.Trim();
            if (passport.Length > 0 && db.EmployeeDocuments.Any(x => x.EmployeeId != selfId
                    && x.DocumentType == EmployeeDocTypes.Passport && x.DocumentNumber == passport))
                throw new InvalidOperationException("Працівник з таким номером паспорта вже існує.");

            var licence = d.DriverLicenseNo.Trim();
            if (licence.Length > 0 && db.EmployeeDocuments.Any(x => x.EmployeeId != selfId
                    && x.DocumentType == EmployeeDocTypes.DriverLicense && x.DocumentNumber == licence))
                throw new InvalidOperationException("Працівник з таким водійським посвідченням вже існує.");
        }

        // Записує ПІБ, ІПН і документи працівника. Документи переписуються повністю за даними форми.
        private static void ApplyDetails(AppDbContext db, EmployeeEntity emp, EmployeeDetails d)
        {
            emp.LastName = NullIfEmpty(d.LastName);
            emp.FirstName = NullIfEmpty(d.FirstName);
            emp.MiddleName = NullIfEmpty(d.MiddleName);
            emp.TaxId = NullIfEmpty(d.Ipn);
            emp.Address = d.Address?.Trim() ?? "";

            db.EmployeeDocuments.RemoveRange(db.EmployeeDocuments.Where(x => x.EmployeeId == emp.Id));

            var now = DateTime.UtcNow;

            // Дату видачі форма не збирає, тому IssueDate = дата внесення в систему
            DocEntity NewDoc(int type, string number) => new()
            {
                EmployeeId = emp.Id,
                DocumentType = type,
                DocumentNumber = number.Trim(),
                IssueDate = now,
                IssuedBy = "",
                Details = ""
            };

            if (!string.IsNullOrWhiteSpace(d.PassportNo) || !string.IsNullOrWhiteSpace(d.Unzr))
            {
                var doc = NewDoc(EmployeeDocTypes.Passport, d.PassportNo);
                doc.Details = d.PassportType;
                doc.UniqueRecordNumber = NullIfEmpty(d.Unzr);
                db.EmployeeDocuments.Add(doc);
            }

            if (!string.IsNullOrWhiteSpace(d.LaborBookNo))
            {
                var doc = NewDoc(EmployeeDocTypes.LaborBook, d.LaborBookNo);
                doc.Details = d.LaborBookType;
                db.EmployeeDocuments.Add(doc);
            }

            if (!string.IsNullOrWhiteSpace(d.DiplomaNo) || !string.IsNullOrWhiteSpace(d.EducationPlace))
            {
                var doc = NewDoc(EmployeeDocTypes.Diploma, d.DiplomaNo);
                doc.InstitutionName = NullIfEmpty(d.EducationPlace);
                doc.GraduationYear = int.TryParse(d.EducationYear.Trim(), out var year) ? year : null;
                db.EmployeeDocuments.Add(doc);
            }

            if (!string.IsNullOrWhiteSpace(d.MedNo) || !string.IsNullOrWhiteSpace(emp.MedicalCertExpiry))
            {
                var doc = NewDoc(EmployeeDocTypes.MedicalBook, d.MedNo);
                doc.ExpiryDate = ParseDate(emp.MedicalCertExpiry);
                doc.Details = "Довідка 083/о";
                db.EmployeeDocuments.Add(doc);
            }

            if (!string.IsNullOrWhiteSpace(d.DriverLicenseNo))
            {
                var doc = NewDoc(EmployeeDocTypes.DriverLicense, d.DriverLicenseNo);
                doc.ExpiryDate = ParseDate(d.LicenseExpiry);
                doc.Details = emp.LicenseCategory ?? "";
                db.EmployeeDocuments.Add(doc);
            }

            if (!string.IsNullOrWhiteSpace(d.MilitaryDocNo) || !string.IsNullOrWhiteSpace(d.Vus) || !string.IsNullOrWhiteSpace(d.MilitaryRank))
            {
                var doc = NewDoc(EmployeeDocTypes.Military, d.MilitaryDocNo);
                doc.MilitarySpecialtyCode = NullIfEmpty(d.Vus);
                doc.MilitaryRank = NullIfEmpty(d.MilitaryRank);
                db.EmployeeDocuments.Add(doc);
            }
        }

        // Збережені дані працівника для форми редагування
        public EmployeeDetails GetEmployeeDetails(int id)
        {
            using var db = _contextFactory.CreateDbContext();

            var d = new EmployeeDetails();
            var emp = db.Employees.AsNoTracking().FirstOrDefault(e => e.Id == id);
            if (emp == null)
                return d;

            d.LastName = emp.LastName ?? "";
            d.FirstName = emp.FirstName ?? "";
            d.MiddleName = emp.MiddleName ?? "";
            d.Email = emp.Email ?? "";
            d.Ipn = emp.TaxId ?? "";
            d.Address = emp.Address ?? "";
            d.Login = db.Users.Where(u => u.EmployeeId == id).Select(u => u.Username).FirstOrDefault() ?? "";

            foreach (var doc in db.EmployeeDocuments.AsNoTracking().Where(x => x.EmployeeId == id).ToList())
            {
                switch (doc.DocumentType)
                {
                    case EmployeeDocTypes.Passport:
                        d.PassportNo = doc.DocumentNumber;
                        d.PassportType = string.IsNullOrWhiteSpace(doc.Details) ? "Книжка" : doc.Details;
                        d.Unzr = doc.UniqueRecordNumber ?? "";
                        break;
                    case EmployeeDocTypes.LaborBook:
                        d.LaborBookNo = doc.DocumentNumber;
                        d.LaborBookType = string.IsNullOrWhiteSpace(doc.Details) ? "Паперова" : doc.Details;
                        break;
                    case EmployeeDocTypes.Diploma:
                        d.DiplomaNo = doc.DocumentNumber;
                        d.EducationPlace = doc.InstitutionName ?? "";
                        d.EducationYear = doc.GraduationYear?.ToString() ?? "";
                        break;
                    case EmployeeDocTypes.MedicalBook:
                        d.MedNo = doc.DocumentNumber;
                        break;
                    case EmployeeDocTypes.DriverLicense:
                        d.DriverLicenseNo = doc.DocumentNumber;
                        d.LicenseExpiry = doc.ExpiryDate?.ToString("dd.MM.yyyy") ?? "";
                        break;
                    case EmployeeDocTypes.Military:
                        d.MilitaryDocNo = doc.DocumentNumber;
                        d.Vus = doc.MilitarySpecialtyCode ?? "";
                        d.MilitaryRank = doc.MilitaryRank ?? "";
                        break;
                }
            }

            return d;
        }
        private readonly IDbContextFactory<AppDbContext> _contextFactory;

        public EmployeeService(IDbContextFactory<AppDbContext> contextFactory)
        {
            _contextFactory = contextFactory;
        }

        public event Action? OnChange;

        // Получение сотрудников
        public List<Employee> GetAllEmployees(bool includeBlocked = false)
        {
            using var db = _contextFactory.CreateDbContext();

            return db.Employees
                .AsNoTracking()
                .Where(e => includeBlocked || e.IsActive)
                .OrderBy(e => e.Id)
                .Select(e => new Employee
                {
                    Id = e.Id,
                    FullName = e.FullName,
                    Role = e.RoleNavigation.Name,
                    Phone = e.Phone,
                    LicenseCategory = e.LicenseCategory,
                    MedicalCertExpiry = e.MedicalCertExpiry,
                    IsActive = e.IsActive
                })
                .ToList();
        }

        // Додавання співробітника (разом з обліковим записом для входу, якщо вказано логін)
        public void AddEmployee(Employee employee, EmployeeDetails? details = null)
        {
            using var db = _contextFactory.CreateDbContext();
            using var transaction = db.Database.BeginTransaction();

            string roleName = employee.Role.Trim();

            var role = db.Roles
                .FirstOrDefault(r => r.Name == roleName);

            if (role == null)
            {
                throw new InvalidOperationException(
                    $"Роль '{roleName}' не найдена в таблице Roles."
                );
            }

            var login = (employee.Login ?? "").Trim();
            if (login.Length > 0)
            {
                if ((employee.Password ?? "").Length < 6)
                    throw new InvalidOperationException("Пароль має містити мінімум 6 символів.");

                if (db.Users.Any(u => u.Username == login))
                    throw new InvalidOperationException($"Логін '{login}' вже зайнятий.");
            }
            if (details != null)
                CheckDuplicates(db, 0, employee.Email, details);
            var newEmployee = new EmployeeEntity
            {
                FullName = employee.FullName,
                Role = roleName,
                Phone = employee.Phone,
                LicenseCategory = employee.LicenseCategory,
                MedicalCertExpiry = employee.MedicalCertExpiry,
                IsActive = true,
                Address = "",
                Email = employee.Email?.Trim() ?? "",
                PhotoPath = "",
                RoleId = role.Id
            };

            db.Employees.Add(newEmployee);
            db.SaveChanges();
            if (details != null)
            {
                ApplyDetails(db, newEmployee, details);
                db.SaveChanges();
            }
            if (login.Length > 0)
            {
                db.Users.Add(new TransportIn.Data.Entities.User
                {
                    Username = login,
                    PasswordHash = PasswordHasher.Hash(employee.Password!),
                    Role = role.Id,
                    EmployeeId = newEmployee.Id,
                    FullName = newEmployee.FullName,
                    Phone = newEmployee.Phone
                });
                db.SaveChanges();
            }

            transaction.Commit();

            employee.Id = newEmployee.Id;

            NotifyStateChanged();
        }

        public void UpdateEmployee(
    int id,
    string fullName,
    string roleName,
    string phone,
    string licenseCategory,
    string medicalCertExpiry,
    string login = "",
        string password = "",
    EmployeeDetails? details = null)
        {
            using var db = _contextFactory.CreateDbContext();
            using var transaction = db.Database.BeginTransaction();

            var employee = db.Employees.FirstOrDefault(e => e.Id == id);

            if (employee == null)
                throw new InvalidOperationException("Працівника не знайдено.");

            var role = db.Roles.FirstOrDefault(r => r.Name == roleName.Trim());

            if (role == null)
                throw new InvalidOperationException("Вказану роль не знайдено.");

            employee.FullName = fullName.Trim();
            employee.Role = role.Name;
            employee.RoleId = role.Id;
            employee.Phone = phone.Trim();
            employee.LicenseCategory = licenseCategory.Trim();
            employee.MedicalCertExpiry = medicalCertExpiry.Trim();
            if (details != null)
            {
                CheckDuplicates(db, id, details.Email, details);
                employee.Email = details.Email.Trim();
                ApplyDetails(db, employee, details);
            }
            var user = db.Users.FirstOrDefault(u => u.EmployeeId == id);

            if (user != null)
            {
                var newLogin = login.Trim();

                if (!string.IsNullOrWhiteSpace(newLogin))
                {
                    bool loginExists = db.Users.Any(u =>
                        u.Username == newLogin && u.EmployeeId != id);

                    if (loginExists)
                        throw new InvalidOperationException(
                            $"Логін '{newLogin}' вже використовується.");

                    user.Username = newLogin;
                }

                user.FullName = fullName.Trim();
                user.Phone = phone.Trim();
                user.Role = role.Id;

                // Пароль змінюємо лише якщо введений новий
                if (!string.IsNullOrWhiteSpace(password))
                {
                    if (password.Length < 6)
                        throw new InvalidOperationException(
                            "Пароль повинен містити мінімум 6 символів.");

                    user.PasswordHash = PasswordHasher.Hash(password);
                }
            }

            db.SaveChanges();
            transaction.Commit();

            NotifyStateChanged();
        }
        public void DeleteUserAccount(int employeeId)
        {
            using var db = _contextFactory.CreateDbContext();

            var user = db.Users.FirstOrDefault(u => u.EmployeeId == employeeId);

            if (user == null)
                return;

            db.Users.Remove(user);
            db.SaveChanges();

            NotifyStateChanged();
        }
        // Блокування: працівник лишається в БД з усіма даними й історією, але не може входити в систему
        public void BlockEmployee(int id)
        {
            using var db = _contextFactory.CreateDbContext();

            var employee = db.Employees.FirstOrDefault(e => e.Id == id);
            if (employee == null)
                return;

            employee.IsActive = false;
            db.SaveChanges();

            NotifyStateChanged();
        }
        public void DeleteEmployee(int id)
        {
            using var db = _contextFactory.CreateDbContext();
            using var transaction = db.Database.BeginTransaction();

            var employee = db.Employees.FirstOrDefault(e => e.Id == id);
            if (employee == null)
                return;

            var user = db.Users.FirstOrDefault(u => u.EmployeeId == id);
            if (user != null)
                db.Users.Remove(user);

            db.Employees.Remove(employee);

            try
            {
                db.SaveChanges();
                transaction.Commit();
            }
            catch (DbUpdateException)
            {
                transaction.Rollback();
                throw new InvalidOperationException(
                    "Працівника не можна видалити: він пов'язаний із замовленнями, повідомленнями чи іншою історією. Заблокуйте його замість видалення.");
            }

            NotifyStateChanged();
        }

        // Повторная активация сотрудника
        public void ActivateEmployee(int id)
        {
            using var db = _contextFactory.CreateDbContext();

            var employee = db.Employees
                .FirstOrDefault(e => e.Id == id);

            if (employee == null)
                return;

            employee.IsActive = true;

            db.SaveChanges();

            NotifyStateChanged();
        }

        // Асинхронное получение сотрудников
        public async Task<List<Employee>> GetAllEmployeesAsync()
        {
            await using var db =
                await _contextFactory.CreateDbContextAsync();

            return await db.Employees
      .AsNoTracking()
      .Where(e => e.IsActive)
      .OrderBy(e => e.Id)
                  .Select(e => new Employee
                {
                    Id = e.Id,
                    FullName = e.FullName,
                    Role = e.RoleNavigation.Name,
                    Phone = e.Phone,
                    LicenseCategory = e.LicenseCategory,
                    MedicalCertExpiry = e.MedicalCertExpiry,
                    IsActive = e.IsActive
                })
                .ToListAsync();
        }

        private void NotifyStateChanged()
        {
            OnChange?.Invoke();
        }
    }
}