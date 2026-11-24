using Geo_Blazor.Components;
using Freizeitplaner.Services;
using Neo4j.Driver;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var config = builder.Configuration;

if (args.Contains("--city-network-sync"))
{
    await using var syncDriver = GraphDatabase.Driver(
        config["Neo4j:Uri"]!,
        AuthTokens.Basic(config["Neo4j:Username"]!, config["Neo4j:Password"]!));
    var result = await CityNetworkSync.SynchronizeAsync(syncDriver);
    Console.WriteLine($"{result.Cities} Städte, {result.Nearest} KNN-Verbindungen, " +
                      $"{result.Bridges} Brücken; geändert: {result.Changed}.");
    return;
}

if (args.Contains("--graph-inspect"))
{
    await using var inspectionDriver = GraphDatabase.Driver(
        config["Neo4j:Uri"]!,
        AuthTokens.Basic(config["Neo4j:Username"]!, config["Neo4j:Password"]!));
    await using var inspectionSession = inspectionDriver.AsyncSession();
    var result = await inspectionSession.RunAsync("""
        MATCH (a:Ort)-[r]->(b:Ort)
        RETURN a.typ AS von, type(r) AS beziehung, b.typ AS nach,
               count(r) AS anzahl, collect(r.distanzKm)[0..3] AS beispielDistanzen
        ORDER BY von, beziehung, nach
        """);
    foreach (var row in await result.ToListAsync())
        Console.WriteLine($"{row["von"]} --{row["beziehung"]}--> {row["nach"]}: {row["anzahl"]}, km: {string.Join(", ", row["beispielDistanzen"].As<List<object>>())}");
    var cityResult = await inspectionSession.RunAsync("""
        MATCH (a:Ort)-[r:VERBUNDEN_MIT]-(b:Ort)
        WHERE a.typ = 'Stadt' AND b.typ = 'Stadt' AND a.id < b.id
        RETURN a.name AS a, b.name AS b, r.distanzKm AS km
        ORDER BY a, b
        """);
    foreach (var row in await cityResult.ToListAsync())
        Console.WriteLine($"Stadt: {row["a"]} ↔ {row["b"]} ({row["km"].As<double>():F1} km)");
    var graph = new Neo4jService(inspectionDriver);
    var places = await graph.GetOrte();
    var links = await graph.GetVerbindungen();
    var sample = await graph.GetRoute(places[0].Id, places[^1].Id);
    Console.WriteLine($"Karte: {places.Count} Orte, {links.Count} Verbindungen; Beispielroute: {sample?.Verbindungen.ToString() ?? "keine"} Kanten.");
    return;
}

if (args.Contains("--graph-migrate"))
{
    await using var migrationDriver = GraphDatabase.Driver(
        config["Neo4j:Uri"]!,
        AuthTokens.Basic(config["Neo4j:Username"]!, config["Neo4j:Password"]!));
    await using var migrationSession = migrationDriver.AsyncSession();
    var migrated = await migrationSession.ExecuteWriteAsync(async tx =>
    {
        var result = await tx.RunAsync("""
            MATCH (freizeit:Ort)-[alt:VERBUNDEN_MIT]->(stadt:Ort)
            WHERE freizeit.typ <> 'Stadt' AND stadt.typ = 'Stadt'
            CREATE (freizeit)-[neu:FREIZEITTIPP_IN]->(stadt)
            SET neu = properties(alt)
            DELETE alt
            RETURN count(neu) AS anzahl
            """);
        return (await result.SingleAsync())["anzahl"].As<long>();
    });
    Console.WriteLine($"{migrated} Freizeitort-Stadt-Beziehungen zu FREIZEITTIPP_IN migriert.");
    return;
}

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
builder.Services.AddHostedService<CityNetworkSync>();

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
