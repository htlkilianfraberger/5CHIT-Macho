using Geo_Blazor.Components;
using Freizeitplaner.Services;
using Neo4j.Driver;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var config = builder.Configuration;

builder.Services.AddSingleton<IDriver>(_ =>
    GraphDatabase.Driver(
        config["Neo4j:Uri"]!,
        AuthTokens.Basic(
            config["Neo4j:Username"]!,
            config["Neo4j:Password"]!
        )
    )
);

builder.Services.AddScoped<Neo4jService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
