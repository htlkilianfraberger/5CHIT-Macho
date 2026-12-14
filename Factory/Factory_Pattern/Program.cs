namespace Factory_Pattern;

using Factory_Pattern.Factories;
// Autor: Kilian Fraberger
// Das Abstract Factory Pattern ermöglicht es, Objekte zu erstellen, ohne die konkrete Klasse
// direkt angeben zu müssen. Die Factory entscheidet, welches Objekt erzeugt wird.
// In diesem Beispiel können SmartLight und RGBSmartLight von Shelly oder Loxone
// erstellt werden. Durch Austauschen der Factory kann der Hersteller gewechselt
// werden, ohne den restlichen Code ändern zu müssen.
public class Program
{
    public static void Main()
    {
        ISmartHomeFactory factory = new LoxoneFactory();
        var light = factory.CreateSmartLight("Wohnzimmer");

        light.TurnOn();
        Console.WriteLine($"{factory.Vendor}-Light '{light.Name}' erstellt: {light.IsOn}");
    }
}