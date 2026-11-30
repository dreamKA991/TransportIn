using TransportIn.Components;
using Microsoft.EntityFrameworkCore;
using TransportIn.Data;
using TransportIn.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection")
    ));

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options =>
    {
        options.DetailedErrors = true;
    });
builder.Services.AddScoped<TransportIn.Services.AuthService>();
builder.Services.AddSingleton<TransportIn.Services.EmergencyService>();
builder.Services.AddSingleton<TransportIn.Services.FleetService>();
builder.Services.AddSingleton<TransportIn.Services.OrderService>();
builder.Services.AddSingleton<TransportIn.Services.DriverReportService>();
builder.Services.AddSingleton<TransportIn.Services.HistoryService>();
builder.Services.AddScoped<TransportIn.Services.ExpertRulesService>();
builder.Services.AddSingleton<EmployeeService>();
builder.Services.AddScoped<RoadEventService>();
builder.Services.AddScoped<NotificationService>();
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var factory = scope.ServiceProvider
        .GetRequiredService<IDbContextFactory<AppDbContext>>();

    using var db = factory.CreateDbContext();

    var connection = db.Database.GetDbConnection();

    Console.WriteLine("œŒƒ Àﬁ◊≈ÕÕ¿ﬂ ¡¿«¿: " + connection.Database);
    Console.WriteLine("œŒÀ‹«Œ¬¿“≈À‹: " + connection.DataSource);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();


app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
