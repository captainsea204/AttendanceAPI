using Gimtask.Api.Data;
using Gimtask.Api.Models;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Configure CORS for SignalR
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll",
        policy => policy.SetIsOriginAllowed(_ => true) // SignalR requires specific origin allowance
                        .AllowAnyMethod()
                        .AllowAnyHeader()
                        .AllowCredentials()); // SignalR requires credentials
});

// Configure SQL Server Database
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Configure Hikvision Settings
builder.Services.Configure<HikvisionSettings>(builder.Configuration.GetSection("HikvisionSettings"));

// Register HikvisionApiService with HttpClient (supporting Digest Authentication)
builder.Services.AddHttpClient<Gimtask.Api.Services.IHikvisionApiService, Gimtask.Api.Services.HikvisionApiService>((serviceProvider, client) =>
{
    // Basic settings if needed, but credentials are on the handler
})
.ConfigurePrimaryHttpMessageHandler(serviceProvider =>
{
    var settings = serviceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<HikvisionSettings>>().Value;
    return new HttpClientHandler
    {
        Credentials = new System.Net.NetworkCredential(settings.Username, settings.Password),
        PreAuthenticate = false // Let HttpClient negotiate Digest auth after 401 challenge
    };
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// app.UseHttpsRedirection(); // Disable to allow Hikvision HTTP webhook

app.UseDefaultFiles();
app.UseStaticFiles();

// Enable CORS
app.UseCors("AllowAll");

app.UseAuthorization();
app.MapControllers();
app.MapHub<Gimtask.Api.Hubs.AttendanceHub>("/hubs/attendance");

// Data Seeding
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    
    // Seed data only if no data exists
    if (!context.AttendanceRawLogs.Any())
    {
        var today = DateTime.UtcNow.Date;
        
        context.AttendanceRawLogs.AddRange(
            new AttendanceRawLog { EmployeeCode = "00000001", EmployeeName = "NGUYEN VAN A", ScanTime = today.AddHours(8).AddMinutes(5), DeviceSerial = "DS-K1T804AMF", AuthMode = 1, CreatedAt = DateTime.UtcNow },
            new AttendanceRawLog { EmployeeCode = "00000001", EmployeeName = "NGUYEN VAN A", ScanTime = today.AddHours(17).AddMinutes(30), DeviceSerial = "DS-K1T804AMF", AuthMode = 1, CreatedAt = DateTime.UtcNow },
            new AttendanceRawLog { EmployeeCode = "00000002", EmployeeName = "TRAN THI B", ScanTime = today.AddHours(7).AddMinutes(55), DeviceSerial = "DS-K1T804AMF", AuthMode = 2, CreatedAt = DateTime.UtcNow },
            new AttendanceRawLog { EmployeeCode = "00000002", EmployeeName = "TRAN THI B", ScanTime = today.AddHours(18).AddMinutes(15), DeviceSerial = "DS-K1T804AMF", AuthMode = 1, CreatedAt = DateTime.UtcNow },
            new AttendanceRawLog { EmployeeCode = "00000003", EmployeeName = "LE VAN C", ScanTime = today.AddHours(8).AddMinutes(15), DeviceSerial = "DS-K1T804AMF", AuthMode = 3, CreatedAt = DateTime.UtcNow }
        );
        context.SaveChanges();
    }
}

app.Run();
