using System.Collections.Generic;

/// <summary>Picture and text of every step of the training area. The voice is Resources/Tutorial/Voice/[key].</summary>
public static class TutorialSteps
{
    public class Info
    {
        public string Picture, Title, Text;
    }

    static readonly Dictionary<string, Info> All = new Dictionary<string, Info>
    {
        ["Welcome"] = I("ThumbsUp", "Welkom!", "Hier oefen je alle handgebaren."),
        ["WalkThumb"] = I("ThumbsUp", "Lopen", "Rechterduim omhoog. Je loopt waar je kijkt."),
        ["StopWalk"] = I("OpenHand", "Stoppen", "Doe je rechterhand open."),
        ["TeleportOn"] = I("PeaceLeft", "Teleporteren aan", "V-teken met links, 2 seconden."),
        ["Teleport"] = I("Point", "Teleporteren", "Wijs met links naar de groene cirkel en houd stil."),
        ["TeleportOff"] = I("PeaceLeft", "Weer gewoon lopen", "V-teken met links, 2 seconden."),
        ["ClipOpen"] = I("PeaceRight", "Klembord open", "V-teken met rechts."),
        ["ClipClose"] = I("PeaceRight", "Klembord weg", "Nog een keer een V-teken met rechts."),
        ["StepBack"] = I("StopSign", "Omstanders achteruit", "Duw je linkerhand plat naar voren."),
        ["Bystander"] = I("Bystander", "Omstander aanspreken", "Raak zijn schouder aan."),
        ["Kneel"] = I("ThumbsDown", "Knielen", "Duim omlaag, 1 seconde."),
        ["Shake"] = I("Shake", "Bewustzijn controleren", "Handen op de witte handen."),
        ["Call112"] = I("Bystander", "Laat 112 bellen", "Raak de omstander nog een keer aan."),
        ["Airway"] = I("Airway", "Luchtweg openen", "Handen op de witte handen bij het hoofd."),
        ["Compress"] = I("Compress", "Borstcompressies", "Handen midden op de borst."),
        ["Breaths"] = I("Breaths", "Beademen", "Hand naar de witte hand bij de mond."),
        ["AedOpen"] = I("AedOpen", "AED openen", "Raak de AED aan."),
        ["AedPads"] = I("AedPads", "Elektroden plakken", "Handen op de blauwe ringen."),
        ["AedShock"] = I("AedOpen", "Schok geven", "Raak de AED nog een keer aan."),
        ["KneelMove"] = I("ThumbsUp", "Geknield bewegen", "Rechterduim omhoog, naar de groene cirkel."),
        ["Stand"] = I("ThumbsDown", "Opstaan", "Duim omlaag, 1 seconde."),
        ["LookBoth"] = I("LookBoth", "Oversteken", "Kijk naar links en naar rechts."),
        ["Cross"] = I("ThumbsUp", "Oversteken", "De auto's stoppen. Loop naar de bushalte."),
        ["WaitBus"] = I("Bus", "De bus komt eraan", "Wacht bij de halte."),
        ["BoardBus"] = I("Bus", "Instappen", "Loop naar de deur van de bus."),
    };

    static Info I(string picture, string title, string text) => new Info { Picture = picture, Title = title, Text = text };

    public static Info Get(string key) => key != null && All.TryGetValue(key, out var info) ? info : null;
    public static IEnumerable<string> Keys => All.Keys;
}
