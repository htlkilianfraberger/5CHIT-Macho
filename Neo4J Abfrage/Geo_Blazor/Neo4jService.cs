using Neo4j.Driver;

namespace Freizeitplaner.Services;

public record Ort(string Id, string Name, double? Latitude, double? Longitude);

public record Verbindung(string VonId, string NachId, string Typ, double DistanzKm);

public record Route(
    List<Ort> Orte,
    long Verbindungen,
    double DistanzKm);

public class Neo4jService(IDriver driver)
{
    private async Task<List<IRecord>> Query(
        string cypher,
        object? parameters = null)
    {
        await using var session = driver.AsyncSession();

        return await session.ExecuteReadAsync(async tx =>
        {
            var result = await tx.RunAsync(cypher, parameters);
            return await result.ToListAsync();
        });
    }

    public async Task<List<Ort>> GetOrte()
    {
        const string cypher = """
            MATCH (o:Ort)
            WHERE o.id IS NOT NULL
            RETURN o.id AS id, o.name AS name,
                   o.standort.latitude AS latitude,
                   o.standort.longitude AS longitude
            ORDER BY name
            """;

        var records = await Query(cypher);

        return records.Select(r => new Ort(
            r["id"].As<string>(),
            r["name"].As<string>(),
            r["latitude"].As<double?>(),
            r["longitude"].As<double?>()
        )).ToList();
    }

    public async Task<List<Verbindung>> GetVerbindungen()
    {
        const string cypher = """
            MATCH (von:Ort)-[r:VERBUNDEN_MIT|FREIZEITTIPP_IN]->(nach:Ort)
            WHERE von.id IS NOT NULL AND nach.id IS NOT NULL
            RETURN von.id AS vonId, nach.id AS nachId, type(r) AS typ,
                   r.distanzKm AS distanzKm
            """;

        var records = await Query(cypher);
        return records.Select(r => new Verbindung(
            r["vonId"].As<string>(),
            r["nachId"].As<string>(),
            r["typ"].As<string>(),
            r["distanzKm"].As<double>())).ToList();
    }

    public async Task<Route?> GetRoute(string startId, string zielId)
    {
        var orte = (await GetOrte()).ToDictionary(o => o.Id);
        if (!orte.ContainsKey(startId) || !orte.ContainsKey(zielId))
            return null;

        var nachbarn = orte.Keys.ToDictionary(id => id, _ => new List<(string Id, double Km)>());
        foreach (var kante in await GetVerbindungen())
        {
            if (!nachbarn.ContainsKey(kante.VonId) || !nachbarn.ContainsKey(kante.NachId)) continue;
            nachbarn[kante.VonId].Add((kante.NachId, kante.DistanzKm));
            nachbarn[kante.NachId].Add((kante.VonId, kante.DistanzKm));
        }

        var distanzen = new Dictionary<string, double> { [startId] = 0 };
        var vorgaenger = new Dictionary<string, string>();
        var offen = new PriorityQueue<string, double>();
        offen.Enqueue(startId, 0);
        while (offen.TryDequeue(out var id, out var distanz))
        {
            if (distanz > distanzen[id]) continue;
            if (id == zielId) break;
            foreach (var (nachbar, km) in nachbarn[id])
            {
                var neu = distanz + km;
                if (distanzen.TryGetValue(nachbar, out var bisher) && neu >= bisher) continue;
                distanzen[nachbar] = neu;
                vorgaenger[nachbar] = id;
                offen.Enqueue(nachbar, neu);
            }
        }

        if (!distanzen.TryGetValue(zielId, out var gesamtKm)) return null;
        var pfad = new List<Ort>();
        for (var id = zielId; ; id = vorgaenger[id])
        {
            pfad.Add(orte[id]);
            if (id == startId) break;
        }
        pfad.Reverse();
        return new Route(pfad, pfad.Count - 1, gesamtKm);
    }
}
