
using Neo4j.Driver;

const string uri = "bolt://localhost:7687";
const string username = "neo4j";
const string password = "password123";

await using var driver = GraphDatabase.Driver(
    uri,
    AuthTokens.Basic(username, password)
);

try
{
    await driver.VerifyConnectivityAsync();
    Console.WriteLine("Mit Neo4j verbunden!");
}
catch (Exception ex)
{
    Console.WriteLine($"Verbindung fehlgeschlagen: {ex.Message}");
    return;
}

while (true)
{
    Console.WriteLine("\n===== FREIZEITPLANER =====");
    Console.WriteLine("1 - Kürzesten Weg finden");
    Console.WriteLine("2 - Freizeitorte in der Nähe");
    Console.WriteLine("3 - Orte nach Bundesland");
    Console.WriteLine("4 - Direkte Verbindungen");
    Console.WriteLine("5 - Netzwerk überprüfen");
    Console.WriteLine("6 - Alle Orte anzeigen");
    Console.WriteLine("0 - Beenden");
    Console.Write("Auswahl: ");

    string? auswahl = Console.ReadLine();

    try
    {
        switch (auswahl)
        {
            case "1":
                await KuerzesterWeg();
                break;
            case "2":
                await OrteInDerNaehe();
                break;
            case "3":
                await OrteNachBundesland();
                break;
            case "4":
                await DirekteVerbindungen();
                break;
            case "5":
                await NetzwerkPruefen();
                break;
            case "6":
                await AlleOrte();
                break;
            case "0":
                return;
            default:
                Console.WriteLine("Ungültige Auswahl.");
                break;
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Fehler: {ex.Message}");
    }
}

// Führt eine Cypher-Abfrage aus und gibt alle Ergebnisse zurück.
async Task<List<IRecord>> Query(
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

// 1. KÜRZESTEN WEG FINDEN
async Task KuerzesterWeg()
{
    Console.Write("Startort: ");
    string start = Console.ReadLine() ?? "";

    Console.Write("Zielort: ");
    string ziel = Console.ReadLine() ?? "";

    const string cypher = """
        MATCH (a:Ort {name: $start})
        MATCH (b:Ort {name: $ziel})
        MATCH p = shortestPath(
            (a)-[:VERBUNDEN_MIT|FREIZEITTIPP_IN*]-(b)
        )
        RETURN
            [n IN nodes(p) | n.name] AS route,
            length(p) AS anzahl,
            reduce(
                km = 0.0,
                r IN relationships(p) |
                km + r.distanzKm
            ) AS distanz
        """;

    var records = await Query(cypher, new { start, ziel });

    if (records.Count == 0)
    {
        Console.WriteLine("Keine Verbindung gefunden.");
        return;
    }

    var record = records[0];

    var route = record["route"].As<List<string>>();
    long anzahl = record["anzahl"].As<long>();
    double distanz = record["distanz"].As<double>();

    Console.WriteLine("\n===== ROUTE =====");

    for (int i = 0; i < route.Count; i++)
    {
        Console.WriteLine(route[i]);

        if (i < route.Count - 1)
            Console.WriteLine("   |");
        if (i < route.Count - 1)
            Console.WriteLine("   v");
    }

    Console.WriteLine($"\nVerbindungen: {anzahl}");
    Console.WriteLine($"Summe der Luftlinien: {distanz:F1} km");
    Console.WriteLine("Hinweis: Weg mit den wenigsten Kanten, keine echte Navigation.");
}

// 2. FREIZEITORTE IN DER NÄHE
async Task OrteInDerNaehe()
{
    Console.Write("Ausgangsort: ");
    string start = Console.ReadLine() ?? "";

    Console.Write("Radius in km: ");

    if (!double.TryParse(Console.ReadLine(), out double radius)
        || radius < 0)
    {
        Console.WriteLine("Ungültiger Radius.");
        return;
    }

    const string cypher = """
        MATCH (a:Ort {name: $start})
        MATCH (b:Ort)
        WHERE a <> b
          AND b.typ <> 'Stadt'
          AND point.distance(
              a.standort,
              b.standort
          ) <= $radius * 1000
        RETURN
            b.name AS name,
            b.typ AS typ,
            round(
                point.distance(
                    a.standort,
                    b.standort
                ) / 1000,
                1
            ) AS entfernung
        ORDER BY entfernung
        """;

    var records = await Query(cypher, new { start, radius });

    Console.WriteLine("\n===== FREIZEITORTE =====");

    foreach (var record in records)
    {
        string name = record["name"].As<string>();
        string typ = record["typ"].As<string>();
        double km = record["entfernung"].As<double>();

        Console.WriteLine($"{name} ({typ}) - {km:F1} km");
    }

    if (records.Count == 0)
        Console.WriteLine("Keine Freizeitorte gefunden.");
}

// 3. ORTE NACH BUNDESLAND
async Task OrteNachBundesland()
{
    Console.Write("Bundesland: ");
    string bundesland = Console.ReadLine() ?? "";

    const string cypher = """
        MATCH (o:Ort)
        WHERE toLower(o.bundesland) = toLower($bundesland)
        RETURN o.name AS name, o.typ AS typ
        ORDER BY o.name
        """;

    var records = await Query(cypher, new { bundesland });

    Console.WriteLine("\n===== ORTE =====");

    foreach (var record in records)
    {
        Console.WriteLine(
            $"{record["name"].As<string>()} " +
            $"({record["typ"].As<string>()})"
        );
    }

    if (records.Count == 0)
        Console.WriteLine("Keine Orte gefunden.");
}

// 4. DIREKTE VERBINDUNGEN
async Task DirekteVerbindungen()
{
    Console.Write("Ort: ");
    string ort = Console.ReadLine() ?? "";

    const string cypher = """
        MATCH (a:Ort {name: $ort})
              -[r:VERBUNDEN_MIT|FREIZEITTIPP_IN]-
              (b:Ort)
        RETURN
            b.name AS ziel,
            r.modus AS modus,
            r.distanzKm AS distanz
        ORDER BY distanz
        """;

    var records = await Query(cypher, new { ort });

    Console.WriteLine("\n===== DIREKTE VERBINDUNGEN =====");

    foreach (var record in records)
    {
        string ziel = record["ziel"].As<string>();
        string modus = record["modus"].As<string>();
        double km = record["distanz"].As<double>();

        Console.WriteLine($"{ziel} - {km:F1} km ({modus})");
    }

    if (records.Count == 0)
        Console.WriteLine("Keine Verbindungen gefunden.");
}

// 5. NETZWERK AUF INSELN PRÜFEN
async Task NetzwerkPruefen()
{
    const string cypher = """
        MATCH (start:Ort {id: 'WIE'})
        MATCH (ziel:Ort)
        WHERE ziel <> start
        OPTIONAL MATCH p = shortestPath(
            (start)-[:VERBUNDEN_MIT|FREIZEITTIPP_IN*]-(ziel)
        )
        WITH ziel, p
        WHERE p IS NULL
        RETURN ziel.name AS name
        """;

    var records = await Query(cypher);

    if (records.Count == 0)
    {
        Console.WriteLine(
            "Alle Orte sind von Wien aus erreichbar!"
        );
    }
    else
    {
        Console.WriteLine("Nicht erreichbare Orte:");

        foreach (var record in records)
            Console.WriteLine(record["name"].As<string>());
    }
}

// 6. ALLE ORTE
async Task AlleOrte()
{
    const string cypher = """
        MATCH (o:Ort)
        RETURN
            o.name AS name,
            o.typ AS typ,
            o.bundesland AS bundesland
        ORDER BY bundesland, name
        """;

    var records = await Query(cypher);

    string? letztesBundesland = null;

    foreach (var record in records)
    {
        string bundesland = record["bundesland"].As<string>();
        string name = record["name"].As<string>();
        string typ = record["typ"].As<string>();

        if (bundesland != letztesBundesland)
        {
            Console.WriteLine($"\n--- {bundesland} ---");
            letztesBundesland = bundesland;
        }

        Console.WriteLine($"{name} ({typ})");
    }
}
