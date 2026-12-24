using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;
using WarehousePro.Web.Components;
using WarehousePro.Web.Api;
using WarehousePro.Web.Data;
using WarehousePro.Web.Models;
using WarehousePro.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/login";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("WarehouseManagers", policy =>
        policy.RequireRole(UserRole.SuperAdmin.ToString(), UserRole.WarehouseManager.ToString(),
            UserRole.DepartmentManager.ToString()));
    options.AddPolicy("WarehouseAdmins", policy =>
        policy.RequireRole(UserRole.SuperAdmin.ToString(), UserRole.WarehouseManager.ToString()));
    options.AddPolicy("SuperAdmins", policy => policy.RequireRole(UserRole.SuperAdmin.ToString()));
});
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("login", limiter =>
    {
        limiter.PermitLimit = 5;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
        limiter.AutoReplenishment = true;
    });
});

var connectionString = builder.Configuration.GetConnectionString("WarehousePro");
if (!string.IsNullOrWhiteSpace(connectionString))
{
    if (connectionString.TrimStart().StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase))
        builder.Services.AddDbContext<WarehouseDbContext>(options => options.UseSqlite(connectionString));
    else
        builder.Services.AddDbContext<WarehouseDbContext>(options => options.UseNpgsql(connectionString));
}
else if (builder.Environment.IsDevelopment())
    builder.Services.AddDbContext<WarehouseDbContext>(options => options.UseInMemoryDatabase("WarehousePro"));
else
    throw new InvalidOperationException("ConnectionStrings:WarehousePro must be configured outside Development.");

builder.Services.AddScoped<WarehouseService>();
builder.Services.AddSingleton<WarehouseUpdateNotifier>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error", createScopeForErrors: true);

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseAntiforgery();
app.MapStaticAssets();

app.MapPost("/auth/login", async (HttpContext context, WarehouseDbContext db, IAntiforgery antiforgery) =>
{
    try
    {
        await antiforgery.ValidateRequestAsync(context);
    }
    catch (AntiforgeryValidationException)
    {
        return Results.BadRequest("Invalid or missing antiforgery token.");
    }

    var email = context.Request.Form["email"].ToString();
    var password = context.Request.Form["password"].ToString();
    var user = await db.Users.FirstOrDefaultAsync(x => x.Email == email && x.IsActive);
    if (user == null)
        return Results.Redirect("/login?error=Invalid credentials");
    var hasher = new PasswordHasher<UserAccount>();
    if (hasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed)
        return Results.Redirect("/login?error=Invalid credentials");

    var claims = new List<System.Security.Claims.Claim>
    {
        new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, user.Id.ToString()),
        new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, user.Name),
        new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, user.Role.ToString())
    };
    if (user.DepartmentId.HasValue)
        claims.Add(new System.Security.Claims.Claim("department_id", user.DepartmentId.Value.ToString()));
    var identity = new System.Security.Claims.ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
        new System.Security.Claims.ClaimsPrincipal(identity));
    return Results.Redirect("/");
}).AllowAnonymous().RequireRateLimiting("login");

app.MapPost("/auth/logout", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).RequireAuthorization();

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.MapWarehouseApi();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
    var provider = db.Database.ProviderName;
    if (provider?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true)
        await db.Database.EnsureCreatedAsync();
    else if (app.Environment.IsDevelopment())
        db.Database.EnsureCreated();
    else
        await db.Database.MigrateAsync();

    if ((app.Environment.IsDevelopment() || provider?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true)
        && !await db.Departments.AnyAsync())
        await SeedAsync(db, app.Environment.IsDevelopment());

    if (!await db.Users.AnyAsync())
    {
        var email = app.Configuration["WarehousePro:InitialAdminEmail"];
        var password = app.Configuration["WarehousePro:InitialAdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("A fresh database requires WarehousePro:InitialAdminEmail and WarehousePro:InitialAdminPassword.");

        var admin = new UserAccount { Name = "System Administrator", Email = email.Trim(), Role = UserRole.SuperAdmin };
        admin.PasswordHash = new PasswordHasher<UserAccount>().HashPassword(admin, password);
        db.Users.Add(admin);
        await db.SaveChangesAsync();
    }
}

app.Run();

static async Task SeedAsync(WarehouseDbContext db, bool seedAdmin = true)
{
    var departments = new[]
    {
        new Department { Name="Frys", Code="FRYS", MinimumStaffing=2 },
        new Department { Name="Kyl", Code="KYL", MinimumStaffing=2 },
        new Department { Name="Mjölk", Code="MJOLK", MinimumStaffing=2 },
        new Department { Name="Kött", Code="KOTT", MinimumStaffing=2 },
        new Department { Name="Torr", Code="TORR", MinimumStaffing=2 },
        new Department { Name="Nonfood", Code="NONFOOD", MinimumStaffing=2 }
    };
    db.Departments.AddRange(departments);

    var shift = new Shift { Name="Morning", StartTime=new TimeOnly(6,0), EndTime=new TimeOnly(14,0), BreakDurationMinutes=30 };
    db.Shifts.Add(shift);

    if (seedAdmin)
    {
        var hasher = new PasswordHasher<UserAccount>();
        var admin = new UserAccount { Name="System Administrator", Email="admin@warehouse.local", Role=UserRole.SuperAdmin };
        admin.PasswordHash = hasher.HashPassword(admin, "Warehouse123!");
        db.Users.Add(admin);
    }

    var employeeNames = new[] { "Anna Larsson", "Erik Nilsson", "Sara Persson", "Jonas Berg", "Maria Karlsson", "Oskar Lund", "Elin Holm", "Mikael Åberg" };
    for (var i = 0; i < employeeNames.Length; i++)
    {
        var names = employeeNames[i].Split(' ');
        var department = departments[i % departments.Length];
        var employee = new Employee
        {
            EmployeeNumber = $"EMP-{i + 1:D4}",
            FirstName = names[0],
            LastName = names[1],
            Email = $"{names[0].ToLowerInvariant()}.{names[1].ToLowerInvariant()}@warehouse.local",
            DefaultDepartmentId = department.Id
        };
        db.Employees.Add(employee);
        db.EmployeeSkills.Add(new EmployeeSkill { Employee = employee, Department = department, QualificationLevel=1 });
        db.EmployeeProductivities.Add(new EmployeeProductivity { Employee=employee, Department=department, AverageColliPerHour=80 + i * 5 });
        db.EmployeeShifts.Add(new EmployeeShift
        {
            Employee=employee,
            Department=department,
            Shift=shift,
            WorkDate=DateTime.Today,
            Status="Present",
            ActualStartTime=DateTime.SpecifyKind(DateTime.Now.AddHours(-2), DateTimeKind.Unspecified),
            BreakTakenMinutes=0
        });
    }

    var today = DateTime.Today;
    foreach (var department in departments)
    {
        var index = Array.IndexOf(departments, department);
        db.Workloads.Add(new Workload
        {
            DepartmentId = department.Id,
            WorkDate = today,
            OriginalColli = 1600 + index * 300,
            AdditionalColli = index % 2 == 0 ? 200 : 0,
            CompletedColli = 400 + index * 100,
            Deadline = today.AddHours(18),
            Priority = index == 3 || index == 4 ? "High" : "Normal",
            Status = WorkloadStatus.InProgress
        });
    }
    await db.SaveChangesAsync();
}
