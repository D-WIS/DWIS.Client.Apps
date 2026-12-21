using DWIS.BlackBoard.SignalValidity;
using DWIS.BlackBoard.SignalValidity.Components;
using DWIS.Client.ReferenceImplementation;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

// Listening port: set "Port" in appsettings.json, with the environment variable "Port",
// or on the command line with "--Port 5300". Several apps can then run side by side.
int port = builder.Configuration.GetValue<int?>("Port") ?? 5240;
builder.WebHost.UseUrls($"http://*:{port}");

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices();
builder.Services.AddSingleton<IOPCUADWISClient, DWIS.Client.ReferenceImplementation.OPCFoundation.DWISClientOPCF>();
builder.Services.AddSingleton<IDWISClientConfiguration>(new DefaultDWISClientConfiguration());
builder.Services.AddSingleton<SignalValidityService>();
builder.Services.AddSingleton<SignalRankingService>();

var app = builder.Build();

app.Services.GetRequiredService<SignalValidityService>().Init();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
