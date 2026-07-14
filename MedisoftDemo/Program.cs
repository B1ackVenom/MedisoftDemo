// Program.cs
using MedisoftDemo.Components;
using MedisoftDemo.Data;
using MedisoftDemo.Services;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// MudBlazor Registration
builder.Services.AddMudServices();

// Register direct raw ADO.NET Infrastructure Repositories
builder.Services.AddScoped<IMedicineRepository, MedicineRepository>();

// Register Singleton orchestration session state memory containers
builder.Services.AddSingleton<UIStateService>();

// Configure native HTTP Client pipeline routing mapping factory loopback layers for Python microservice endpoints
builder.Services.AddHttpClient<IOcrService, OcrService>();

// Register core pipeline automation processors
builder.Services.AddScoped<ScanningManager>();

var app = builder.Build();

// Configure the HTTP pipeline routing context environments
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();
app.MapStaticAssets();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();