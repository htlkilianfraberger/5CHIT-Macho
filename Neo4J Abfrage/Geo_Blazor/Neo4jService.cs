using Neo4j.Driver;

namespace Freizeitplaner.Services;

public record Ort(string Id, string Name);

public record Route(
    List<string> Orte,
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
            RETURN o.id AS id, o.name AS name
            ORDER BY name
            """;

        var records = await Query(cypher);

        return records.Select(r => new Ort(
            r["id"].As<string>(),
            r["name"].As<string>()
        )).ToList();
    }

    public async Task<Route?> GetRoute(string startId, string zielId)
    {
        const string cypher = """
            MATCH (start:Ort {id: $startId})
            MATCH (ziel:Ort {id: $zielId})
            MATCH route = shortestPath(
                (start)-[:VERBUNDEN_MIT*]-(ziel)
            )
            RETURN
                [ort IN nodes(route) | ort.name] AS orte,
                length(route) AS verbindungen,
                reduce(
                    km = 0.0,
                    verbindung IN relationships(route) |
                    km + coalesce(verbindung.distanzKm, 0.0)
                ) AS distanz
            """;

        var records = await Query(cypher, new { startId, zielId });

        if (records.Count == 0)
            return null;

        var record = records[0];

        return new Route(
            record["orte"].As<List<string>>(),
            record["verbindungen"].As<long>(),
            record["distanz"].As<double>()
        );
    }
}
