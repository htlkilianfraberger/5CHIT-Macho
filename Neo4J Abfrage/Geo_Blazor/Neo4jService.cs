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
        var graphName = $"route-{Guid.NewGuid():N}";
        var graphCreated = false;

        await using var session = driver.AsyncSession();

        try
        {
            const string projectGraph = """
                                        CALL gds.graph.project(
                                            $graphName,
                                            'Ort',
                                            {
                                                VERBUNDEN_MIT: {
                                                    properties: 'distanzKm',
                                                    orientation: 'UNDIRECTED'
                                                }
                                            }
                                        )
                                        YIELD graphName
                                        RETURN graphName
                                        """;

            await session.ExecuteReadAsync(async tx =>
            {
                var result = await tx.RunAsync(projectGraph, new { graphName });
                await result.ConsumeAsync();
            });
            graphCreated = true;

            const string cypher = """
                                  MATCH (start:Ort {id: $startId}), (ziel:Ort {id: $zielId})
                                  CALL gds.shortestPath.dijkstra.stream($graphName, {
                                      sourceNode: start,
                                      targetNode: ziel,
                                      relationshipWeightProperty: 'distanzKm'
                                  })
                                  YIELD totalCost, nodeIds
                                  RETURN totalCost AS distanzKm,
                                         [nodeId IN nodeIds | gds.util.asNode(nodeId).id] AS ortIds,
                                         [nodeId IN nodeIds | gds.util.asNode(nodeId).name] AS namen,
                                         [nodeId IN nodeIds | gds.util.asNode(nodeId).standort.latitude] AS breitengrade,
                                         [nodeId IN nodeIds | gds.util.asNode(nodeId).standort.longitude] AS laengengrade
                                  """;

            var record = await session.ExecuteReadAsync(async tx =>
            {
                var result = await tx.RunAsync(cypher, new
                {
                    startId,
                    zielId,
                    graphName
                });
                return await result.SingleOrDefaultAsync();
            });

            if (record is null)
                return null;

            var ids = record["ortIds"].As<List<string>>();
            var namen = record["namen"].As<List<string>>();
            var breitengrade = record["breitengrade"].As<List<double?>>();
            var laengengrade = record["laengengrade"].As<List<double?>>();
            var pfad = ids.Select((id, index) => new Ort(
                id,
                namen[index],
                breitengrade[index],
                laengengrade[index])).ToList();

            return new Route(
                pfad,
                pfad.Count - 1,
                record["distanzKm"].As<double>());
        }
        finally
        {
            if (graphCreated)
            {
                const string dropGraph = """
                                         CALL gds.graph.drop($graphName, false)
                                         YIELD graphName
                                         RETURN graphName
                                         """;

                await session.ExecuteWriteAsync(async tx =>
                {
                    var result = await tx.RunAsync(dropGraph, new { graphName });
                    await result.ConsumeAsync();
                });
            }
        }

#if false // Alter C#-Dijkstra; ersetzt durch Neo4j GDS oben.
        // Alle Orte aus Neo4j laden und anhand ihrer ID speichern
        var orte = (await GetOrte()).ToDictionary(o => o.Id);

        // Prüfen, ob Start- und Zielort existieren
        if (!orte.ContainsKey(startId) || !orte.ContainsKey(zielId))
            return null;

        // Für jeden Ort eine leere Liste seiner Nachbarn erstellen
        var nachbarn = orte.Keys.ToDictionary(
            id => id, _ => new List<(string Id, double Km)>());

        // Alle Verbindungen aus Neo4j laden
        foreach (var kante in await GetVerbindungen())
        {
            // Verbindung in beide Richtungen speichern (ungerichteter Graph)
            nachbarn[kante.VonId].Add((kante.NachId, kante.DistanzKm));
            nachbarn[kante.NachId].Add((kante.VonId, kante.DistanzKm));
        }

        // Dijkstra-Algorithmus

        // Kürzeste bisher bekannte Entfernung vom Start zu jedem Ort
        // Der Startort hat eine Entfernung von 0 km
        var distanzen = new Dictionary<string, double> { [startId] = 0 };

        // Speichert, über welchen Ort man am kürzesten zu einem Ort gelangt
        var vorgaenger = new Dictionary<string, string>();

        // Enthält die noch zu untersuchenden Orte
        // Die Gesamtentfernung vom Start ist die Priorität
        var offen = new PriorityQueue<string, double>();

        // Startort mit Priorität 0 einfügen
        offen.Enqueue(startId, 0);

        // Immer den Ort mit der geringsten Gesamtentfernung entnehmen
        while (offen.TryDequeue(out var id, out var distanz))
        {
            // Veraltete Einträge überspringen, wenn inzwischen
            // ein kürzerer Weg zu diesem Ort gefunden wurde
            if (distanz > distanzen[id]) continue;

            // Sobald das Ziel entnommen wird, steht der kürzeste Weg fest
            if (id == zielId) break;

            // Alle direkten Nachbarn des aktuellen Ortes untersuchen
            foreach (var (nachbar, km) in nachbarn[id])
            {
                // Gesamtentfernung vom Start über den aktuellen Ort
                // bis zum Nachbarn berechnen
                var neu = distanz + km;

                // Nachbarn überspringen, wenn bereits ein gleich langer
                // oder kürzerer Weg zu ihm bekannt ist
                if (distanzen.TryGetValue(nachbar, out var bisher)
                    && neu >= bisher) continue;

                // Neue kürzere Entfernung speichern
                distanzen[nachbar] = neu;

                // Aktuellen Ort als Vorgänger des Nachbarn speichern
                vorgaenger[nachbar] = id;

                // Nachbarn mit der neuen Gesamtentfernung
                // zur weiteren Untersuchung einfügen
                offen.Enqueue(nachbar, neu);
            }
        }

        // Falls keine Entfernung zum Ziel gefunden wurde,
        // existiert kein erreichbarer Pfad
        if (!distanzen.TryGetValue(zielId, out var gesamtKm)) return null;

        // Kürzesten Pfad rekonstruieren
        var pfad = new List<Ort>();

        // Vom Ziel über die gespeicherten Vorgänger
        // schrittweise zum Start zurückgehen
        for (var id = zielId;; id = vorgaenger[id])
        {
            pfad.Add(orte[id]);

            // Rekonstruktion beenden, sobald der Start erreicht ist
            if (id == startId) break;
        }

        // Reihenfolge umdrehen, damit der Pfad vom Start zum Ziel führt
        pfad.Reverse();

        // Route mit Orten, Anzahl der Verbindungen und Gesamtentfernung
        // zurückgeben (Anzahl der Kanten = Anzahl der Knoten - 1)
        return new Route(pfad, pfad.Count - 1, gesamtKm);
#endif
    }
}
