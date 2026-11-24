using Neo4j.Driver;

namespace Freizeitplaner.Services;

public sealed class CityNetworkSync(IDriver driver, ILogger<CityNetworkSync> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var (cities, nearest, bridges, changed) = await SynchronizeAsync(driver);
                if (changed)
                    logger.LogInformation("Stadtnetz aktualisiert: {Cities} Städte, {Nearest} KNN- und {Bridges} Brückenverbindungen.",
                        cities, nearest, bridges);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Stadtnetz konnte nicht synchronisiert werden; nächster Versuch in 30 Sekunden.");
            }
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }

    public static async Task<(int Cities, int Nearest, int Bridges, bool Changed)> SynchronizeAsync(IDriver driver)
    {
        await using var session = driver.AsyncSession();
        var cityResult = await session.RunAsync("""
            MATCH (s:Ort) WHERE s.typ = 'Stadt'
            RETURN s.id AS id, s.standort IS NOT NULL AS hasLocation
            """);
        var cityRows = await cityResult.ToListAsync();
        if (cityRows.Any(r => r["id"] is null || !r["hasLocation"].As<bool>()))
            throw new InvalidOperationException("Mindestens eine Stadt hat keine ID oder Koordinaten.");
        var ids = cityRows.Select(r => r["id"].As<string>()).OrderBy(id => id).ToList();
        if (ids.Count != ids.Distinct().Count())
            throw new InvalidOperationException("Stadt-IDs sind nicht eindeutig.");

        var pairResult = await session.RunAsync("""
            MATCH (a:Ort), (b:Ort)
            WHERE a.typ = 'Stadt' AND b.typ = 'Stadt' AND a.id < b.id
            RETURN a.id AS a, b.id AS b,
                   point.distance(a.standort, b.standort) / 1000.0 AS km
            """);
        var pairs = (await pairResult.ToListAsync()).Select(r => new CityPair(
            r["a"].As<string>(), r["b"].As<string>(), r["km"].As<double>(), "KNN")).ToList();
        if (pairs.Count != ids.Count * (ids.Count - 1) / 2)
            throw new InvalidOperationException("Städtepaare konnten nicht vollständig berechnet werden.");

        var planned = new Dictionary<(string, string), CityPair>();
        foreach (var id in ids)
        {
            foreach (var pair in pairs.Where(p => p.A == id || p.B == id)
                         .OrderBy(p => p.Km).ThenBy(p => p.A).ThenBy(p => p.B).Take(3))
                planned[(pair.A, pair.B)] = pair;
        }

        var parent = ids.ToDictionary(id => id);
        string Root(string id)
        {
            while (parent[id] != id) id = parent[id];
            return id;
        }
        void Connect(CityPair pair) => parent[Root(pair.A)] = Root(pair.B);
        foreach (var pair in planned.Values) Connect(pair);

        while (parent.Keys.Select(Root).Distinct().Count() > 1)
        {
            var bridge = pairs.Where(p => Root(p.A) != Root(p.B))
                .OrderBy(p => p.Km).ThenBy(p => p.A).ThenBy(p => p.B).First();
            var chosen = bridge with { Art = "BRUECKE" };
            planned[(chosen.A, chosen.B)] = chosen;
            Connect(chosen);
        }

        var currentResult = await session.RunAsync("""
            MATCH (a:Ort)-[r:VERBUNDEN_MIT]-(b:Ort)
            WHERE a.typ = 'Stadt' AND b.typ = 'Stadt' AND a.id < b.id
            RETURN a.id AS a, b.id AS b, r.distanzKm AS km, r.art AS art
            """);
        var current = await currentResult.ToListAsync();
        var changed = current.Count != planned.Count || current.Any(r =>
        {
            var key = (r["a"].As<string>(), r["b"].As<string>());
            return !planned.TryGetValue(key, out var edge) ||
                   r["art"].As<string?>() != edge.Art ||
                   r["km"].As<double?>() is not double km || Math.Abs(km - edge.Km) > 0.00001;
        });

        if (changed)
        {
            var edges = planned.Values.Select(p => new Dictionary<string, object>
            {
                ["a"] = p.A, ["b"] = p.B, ["km"] = p.Km, ["art"] = p.Art
            }).ToList();
            await session.ExecuteWriteAsync(async tx =>
            {
                var deletion = await tx.RunAsync("""
                    MATCH (a:Ort)-[r:VERBUNDEN_MIT]-(b:Ort)
                    WHERE a.typ = 'Stadt' AND b.typ = 'Stadt'
                      AND NOT any(edge IN $edges WHERE
                        (edge.a = a.id AND edge.b = b.id) OR
                        (edge.a = b.id AND edge.b = a.id))
                    DELETE r
                    """, new { edges });
                await deletion.ConsumeAsync();
                var upsert = await tx.RunAsync("""
                    UNWIND $edges AS edge
                    MATCH (a:Ort {id: edge.a}), (b:Ort {id: edge.b})
                    MERGE (a)-[r:VERBUNDEN_MIT]-(b)
                    SET r.distanzKm = edge.km, r.art = edge.art
                    """, new { edges });
                await upsert.ConsumeAsync();
                return 0;
            });
        }
        return (ids.Count, planned.Count(p => p.Value.Art == "KNN"),
            planned.Count(p => p.Value.Art == "BRUECKE"), changed);
    }

    private record CityPair(string A, string B, double Km, string Art);
}
