# GRatta's GameModes

**Beta (0.2.10):** expect bugs, and things may change between versions.

Free For All, Gun Game and Survival for any RETUBED map, and a base for your own modes. Needs TubeKit.

## Players
In a supported map, press **GAME MODES** on the VendO: its own screen opens, with the modes, **START
MATCH**, **END MATCH**, **HOME** and the match state. **SETTINGS** on that screen holds every tweak,
stepped with the **-** and **+** buttons (`Map` keeps the map's own value).

## Wrist scoreboard
Needs the Configurable Wrist Menus mod. Look at your left wrist during a match, with that hand empty.
Set it up under **Scoreboard** in the wrist menu's MODS tab.

## Map makers: no code
1. Put a file named `yourmap.gamemodes.json` in your mod's plugin folder:

        { "level": "YourLevelName" }

2. That is all. The game log says `GameModes: in level 'X'` when a level loads: `X` is the name to use.
3. Your map provides the enemies (its own enemy spawns, respawning). GameModes counts your kills.

Every key you can set is shown in `example.gamemodes.json.txt`.
Your map does not depend on GameModes: without it, the file is ignored.

## Survival rounds
Each round sends its own enemies and grows: one per spawn point in round one, one more every round.
Round one sends simple Alert Response officers, and later rounds add riflers, scouts, medics and
SoSec guards. Nothing respawns until the round is cleared - then a short break, then the next round.
Rounds, the break and your lives are set in SETTINGS under SURVIVAL.

The run pays **Scrap**: a little per kill, more for every round cleared. The VendO sells the guns with it -
round one has the pistols, and the heavier gear stays locked, with its price on show, until its round
(SMGs at round 2, carbines at 3, rifles at 4, the heavy guns at 5). Every run starts fresh with 200
Scrap and the guns locked again. This needs **GRatta's Configable Vendo Framework**; without it,
survival plays on with no economy and the map stays a normal sandbox.

## Enemies
By default the map waits quietly: no enemies before a match, they walk in from the map's spawn points
when a match starts, and the field clears when it ends. A match also fires the map's own spawn signals,
so spawns a map gates behind level signals still come in. "Enemies only during a match" in SETTINGS
turns this off, back to the map's own spawning.

In **Free For All**, the spawn points split between two teams by default, so the sosigs fight each other
as well as you - a three-way brawl. **FFA: sosigs fight each other** in SETTINGS turns it off.

Each spawn point picks a random type from the game's combat sosigs when a match starts, and a new one
when its wave is wiped out. A map file can name its own list with
`"enemyProfiles": ["SProfile_AlertResponse_Rifler", "..."]`; **Mix enemy types** in SETTINGS turns it off.

## Enemy respawning
During a match you (or the map file) can set the respawn time, enemies per spawn point, how close you
can stand before a respawn is held back (TubeKit's default is 15 m), and when bodies are removed.
This works on the enemy spawns of TubeKit levels. END MATCH restores the map's own values.

## Records
Every finished match keeps its best numbers for that map and mode, in the mod's config: the best
streak, the most kills, and the fastest win. The scoreboard's **Records** line shows them.

## Modders: add a mode
Reference `GameModes.dll`, then:

```csharp
using BepInEx;
using Gratta.GameModes;

[BepInPlugin("you.headhunt", "Head Hunt", "1.0.0")]
[BepInDependency("gratta.gamemodes")]
public class HeadHunt : BaseUnityPlugin
{
    void Awake() { Modes.Register(new Mode()); }

    class Mode : GameMode
    {
        public override string Id => "hunt";
        public override string Name => "Hunt";
        public override void Declare(OptionList o) => o.Number("huntTarget", "Hunt: kills", 10, 100);
        public override void OnStart(Match m) => m.GiveWeapon(m.Weapons()[0]);
        public override void OnKill(Match m)
        {
            if (m.Kills >= m.Number("huntTarget")) m.Win("hunt complete");
        }
    }
}
```

Override `Status(match)` to put your mode's progress on the scoreboard.

Callbacks: `OnStart`, `OnKill`, `OnDeath`, `OnRespawn`, `OnEnd`, `OnTick`.
On `Match`: `Kills`, `Deaths`, `Number`, `Switch`, `MapData`, `Weapons`, `Loadout`, `GiveWeapon`,
`KillSound`, `UpSound`, `DownSound`, `Log`, `Win`, `Lose`, `Override`, `Victory`.
