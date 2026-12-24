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

// NEW: Register Dispatch Verification Services (CRUCIAL FIX: ALL ARE SINGLETON TO SHARE GLOBAL STATE)
builder.Services.AddSingleton<DispatchStockService>();
builder.Services.AddSingleton<SummaryParserService>();
builder.Services.AddSingleton<DispatchVerificationService>(); // <--- THE IMPORTANT FIX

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
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

// ============================================================
// 🚀 LOAD THE EXACT DISPATCH FILE IMMEDIATELY ON STARTUP
// ============================================================
// Since the services are Singleton, we can resolve them directly 
// without creating an isolated scope.
var parser = app.Services.GetRequiredService<SummaryParserService>();
var verifier = app.Services.GetRequiredService<DispatchVerificationService>();
var logger = app.Services.GetRequiredService<ILogger<Program>>();

var dispatchFile = builder.Configuration["Dispatch:SummaryFile"];
var path = !string.IsNullOrWhiteSpace(dispatchFile)
    ? Path.GetFullPath(dispatchFile)
    : Path.Combine(app.Environment.ContentRootPath, "DispatchSummaries", "warehouse_dispatch_summary.docx");

if (File.Exists(path))
{
    var items = await parser.ParseFileAsync(path);
    if (items != null && items.Count > 0)
    {
        verifier.StartNewSession(items);
        logger.LogInformation("✅ Loaded {Count} dispatch items directly into the Global Singleton!", items.Count);
    }
    else
    {
        logger.LogWarning("⚠️ File parsed but returned 0 items.");
    }
}
else
{
    logger.LogWarning("⚠️ File not found at: {Path}", path);
}
// ============================================================

app.Run();