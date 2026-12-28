# EHBO-VR

EHBO-VR is een Nederlandstalige VR-training voor de Meta Quest. Mbo-studenten oefenen wat ze moeten doen als iemand plotseling in elkaar zakt. Je speelt met je eigen handen, zonder controllers.

> **Let op:** deze app is een oefenmiddel en vervangt geen gecertificeerde EHBO-training. Een deskundige moet de medische inhoud nog controleren.

## Wat je oefent

1. Een omstander om hulp vragen
2. Het bewustzijn van het slachtoffer controleren
3. 112 laten bellen, met een centralist die uitleg geeft
4. De luchtweg openen
5. Borstcompressies en beademing geven
6. Een AED aansluiten en gebruiken

Je begint in een school met een tutorial. Daarna brengt een schoolbus je naar het park voor het echte scenario. Je kunt de tutorial overslaan.

## Besturing

| Gebaar | Hand | Wat het doet |
|---|---|---|
| Duim omhoog | Rechts | Lopen in de kijkrichting |
| Hand open | Rechts | Stoppen |
| Duim omlaag, 1 seconde | Links of rechts | Knielen of opstaan |
| V-teken, een halve seconde | Rechts | Klembord openen of sluiten |
| V-teken, 2 seconden | Links | Wisselen tussen lopen en teleporteren |
| Wijzen en stilhouden, 1 seconde | Links | Teleporteren, als dat aan staat |
| Handen op de witte handen | Beide | EHBO-handeling uitvoeren |

## Wat je nodig hebt

- Meta Quest met handtracking en ontwikkelaarsmodus aan (gebruikt op een Quest 3)
- Unity **6000.2.2f1** met Android Build Support, Android SDK & NDK Tools en OpenJDK
- USB-C-kabel die data doorgeeft
- Ongeveer 40 GB vrije schijfruimte

## Project openen

1. Clone of download deze repository.
2. Kies in Unity Hub **Add project from disk** en selecteer de projectmap.
3. Open het project. De eerste keer kan dit lang duren.
4. Kies bij **File > Build Profiles** het platform **Android**.
5. Open `Assets/EHBO-VR/Scenes/Tutorial scene.unity`.

## Bouwen en installeren

1. Kies in Unity **Build > Build Quest APK**. De app komt in `Builds/Android/EHBO-VR.apk`.
2. Sluit de Quest aan en sta USB-foutopsporing toe in de bril.
3. Installeer de app met `adb`:

```powershell
adb devices
adb install -r "Builds\Android\EHBO-VR.apk"
```

Start EHBO-VR daarna vanuit de bibliotheek in de bril. De APK zelf staat niet in deze repository.

## Belangrijke bestanden

| Wat | Waar |
|---|---|
| Tutorial | `Assets/EHBO-VR/Scenes/Tutorial scene.unity` |
| Parkscenario | `Assets/EHBO-VR/Scenes/New Park Scene.unity` |
| Volgorde van de EHBO-stappen | `Assets/EHBO-VR/Scripts/EHBO Procedure/EHBOStappenChecker.cs` |
| 112-gesprek | `Assets/EHBO-VR/Scripts/NPCInteraction/Emergency112.cs` |
| Handgebaren | `Assets/EHBO-VR/Scripts/HandGestureControls.cs` |
| Automatische tests | `Assets/EHBO-VR/Tutorial/Editor/TutorialPlayTest.cs` |
| Buildscript | `Assets/Editor/QuestBuild.cs` |

## Documentatie

In [EHBO-VR_Builddocumentatie.docx](EHBO-VR_Builddocumentatie.docx) staat alles uitgebreid: hoe de app werkt, testen, problemen oplossen en ideeën voor uitbreiding.

## Licentie

Er is nog geen licentie gekozen. Het project bevat modellen en geluiden van anderen. Controleer hun licenties voordat je het project deelt of publiceert.

## Team

Team Education Futures Lab
