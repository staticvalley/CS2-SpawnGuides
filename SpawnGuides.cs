using System.Drawing;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Utils;
using Microsoft.Extensions.Logging;

namespace SpawnMarkers;

public class SpawnMarkersPlugin : BasePlugin
{
    public override string ModuleName => "SpawnMarkers";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "@staticvalley";
    public override string ModuleDescription => "highlights every T/CT spawn with a colored outline; press `interact` on one to teleport to it";

    // visual constants
    private const float MarkerRectSize = 40f;   // size of marker rectangle (in hammer units)
    private const float RectHeight = 3f;        // vertical distance from spawn origin of marker (height off floor)
    private const float MarkerThickness = 1.5f; // thickness of marker guide beams
    private const float MaxInteract = 4000f;    // maximum interactable distance

    private readonly List<SpawnMarker> _markers = new(); // list of currently active/drawn markers

    /// <summary>
    /// holds hardcoded spawn origins for a map, seperated by t/ct spawns
    /// </summary>
    private record MapSpawns(
        Vector[] TSpawns,
        Vector[] CTSpawns
    );

    /// <summary>
    /// probably a lazy way to do this, but this is a constant hashmap of premier/comp mode spawns
    /// using the following for competitive mode spawn info: 
    /// https://steamcommunity.com/sharedfiles/filedetails/?id=3046546468
    /// https://www.reddit.com/r/GlobalOffensive/comments/17bvxvy/cs2_map_spawns_all_premier_maps_for_practice/
    /// im too lazy right now to check if they are all exact, but i think they are all correct of glance
    /// if any are wrong, feel free to place a PR with the correct value for a spawn
    /// </summary>
    private static readonly Dictionary<string, MapSpawns> PremierSpawns = new()
    {
        ["de_dust2"] = new(
            TSpawns:
            [
                new(-1181.000000f, -754.000000f, 120.181252f),
                new(-1141.000000f, -808.000000f, 116.685997f),
                new(-1076.000000f, -843.000000f, 116.789474f),
                new(-1015.000000f, -808.000000f, 116.082619f),
                new(-980.000000f, -754.000000f, 120.181252f),
                new(-857.506531f, -738.361328f, 122.089119f),
                new(-822.365173f, -795.642090f, 117.264008f),
                new(-760.662964f, -836.174011f, 117.071785f),
                new(-696.844604f, -806.623718f, 116.708214f),
                new(-657.271362f, -755.879639f, 119.884010f),
                new(-533.000000f, -754.000000f, 113.848984f),
                new(-493.000000f, -808.000000f, 108.563385f),
                new(-428.000000f, -843.000000f, 95.296295f),
                new(-367.000000f, -808.000000f, 83.744965f),
                new(-332.000000f, -754.000000f, 78.877106f),
            ],
            CTSpawns:
            [
                new(160.122742f, 2369.676270f, -119.918701f),
                new(182.249908f, 2439.011719f, -120.968750f),
                new(258.159393f, 2480.553711f, -121.076660f),
                new(334.368744f, 2433.733643f, -120.362549f),
                new(351.392120f, 2352.942383f, -120.474915f), 
            ]                             
        ),
        ["de_cache"] = new(
            TSpawns:
            [
                new(2916.768555f,   69.417786f, 1608.000122f),
                new(3019.268555f,  225.417786f, 1615.999023f),
                new(3077.768555f,  135.917786f,      1616.0f),
                new(3041.768555f,  -21.082214f, 1608.000122f),
                new(3094.268555f, -152.582214f, 1608.000244f),
            ],
            CTSpawns:
            [
                // four spawns are always taken
                new(-1488.283203f, 706.819336f, 1614.000000f),
                new(-1400.283203f, 706.819336f, 1614.000000f),
                new(-1488.283203f, 874.819336f, 1614.000000f),
                new(-1400.283203f, 874.819336f, 1614.031250f),
                // fifth spawn is taken from the ones below randomly
                new(-1448.283203f, 618.819336f, 1614.000000f),
                new(-1600.283203f, 618.819336f, 1614.000000f),
                new(-1560.283203f, 706.819336f, 1614.031250f),
                new(-1648.283203f, 706.819336f, 1614.031250f),
                new(-1448.283203f, 794.819336f, 1614.000000f),
                new(-1524.283203f, 794.819336f, 1614.000000f),
            ]
        ),
        ["de_mirage"] = new(
            TSpawns:
            [
                new(1216.00f, -115.00f, -160.95f),
                new(1216.00f, -211.00f, -158.60f),
                new(1136.00f,  32.000f, -158.78f),
                new(1136.00f,  -64.00f, -158.69f),
                new(1136.00f, -256.00f, -158.83f),
                new(1296.00f,  32.000f, -161.96f),
                new(1216.00f, -307.04f, -158.81f),
                new(1136.00f, -160.00f, -158.66f),
                new(1296.00f, -352.00f, -161.96f),
                new(1216.00f, -016.00f, -160.95f),
            ],
            CTSpawns:
            [
                new(-1776.00f, -1976.00f, -260.06f),
                new(-1656.00f, -1976.00f, -261.90f),
                new(-1720.00f, -1896.00f, -262.12f),
                new(-1656.00f, -1800.00f, -261.80f),
                new(-1776.00f, -1800.00f, -260.18f),
            ]
        ),
        // 5 unit increase on vertical placement due to water in t spawn
        ["de_ancient"] = new(
            TSpawns:
            [
                new(-584.00f, -2288.00f, -156.79f + 5f),
                new(-456.00f, -2288.00f, -157.25f + 5f),
                new(-328.00f, -2288.00f, -157.25f + 5f),
                new(-520.00f, -2224.00f, -157.25f + 5f),
                new(-392.00f, -2224.00f, -157.25f + 5f),
            ],
            CTSpawns:
            [
                new(-256.00f, 1728.00f, 30.94f),
                new(-192.00f, 1696.00f, 30.76f),
                new(-448.00f, 1728.00f, 35.33f),
                new(-352.00f, 1728.00f, 33.64f),
                new(-512.00f, 1696.00f, 30.75f),
            ]
        ),
        ["de_anubis"] = new(
            TSpawns:
            [
                new(-384.00f, -1552.00f, -6.03f),
                new(-328.00f, -1528.00f, -6.03f),
                new(-234.00f, -1503.07f, -6.03f),
                new(-154.00f, -1503.07f, -6.03f),
                new(-304.00f, -1608.00f, -6.03f),
                new(-240.00f, -1696.00f,  8.03f),
                new(-264.00f, -1560.00f, -6.03f),
                new(-416.00f, -1608.00f,  1.56f),
                new(-144.00f, -1568.00f, -6.03f),
                new(-128.00f, -1632.00f,  -3.1f),
                new(-416.00f, -1696.00f,  8.03f),
            ],
            CTSpawns:
            [
                new(-608.00f, 2120.00f, 22.04f),
                new(-400.00f, 2192.00f, 24.35f),
                new(-476.00f, 2216.00f, 30.28f),
                new(-560.00f, 2192.00f, 24.34f),
                new(-360.00f, 2120.00f, 22.05f),
            ]
        ),
        ["de_nuke"] = new(
            TSpawns:
            [
                new(-1878.00f,  -980.00f, -409.96f),
                new(-1808.00f, -1025.00f, -409.96f),
                new(-1874.00f, -1076.00f, -409.96f),
                new(-1947.01f,  -965.10f, -409.96f),
                new(-1947.01f, -1102.10f, -409.96f),
                new(-1832.00f, -1160.00f, -409.96f),
                new(-1929.00f, -1025.00f, -409.96f),
                new(-1808.00f, -1089.00f, -409.96f),
            ],
            CTSpawns:
            [
                new(2512.00f, -504.00f, -343.40f),
                new(2504.00f, -344.00f, -345.96f),
                new(2584.00f, -504.00f, -345.96f),
                new(2585.00f, -344.00f, -345.96f),
                new(2552.00f, -424.00f, -345.96f),
            ]
        ),
        ["de_inferno"] = new(
            TSpawns:
            [
                new(-1520.06f, 430.89f, -58.03f),
                new(-1586.52f, 440.79f, -58.03f),
                new(-1657.23f, 419.58f, -58.03f),
                new(-1675.61f, 351.69f, -58.03f),
                new(-1662.18f, 288.76f, -58.03f),
            ],
            CTSpawns:
            [
                new(2493.00f, 2090.00f, 138.36f),
                new(2292.06f, 2027.69f, 141.45f),
                new(2397.00f, 2079.00f, 138.61f),
                new(2456.83f, 2153.16f, 138.05f),
                new(2353.00f, 1977.00f, 141.07f),
                new(2472.34f, 2005.96f, 139.86f),
            ]
        ),
        // overpass spawns are rotated on diag
        ["de_overpass"] = new(
            TSpawns:
            [
                new(-1448.00f, -3076.00f, 267.44f),
                new(-1363.00f, -3122.00f, 262.90f),
                new(-1422.38f, -3129.72f, 270.70f),
                new(-1395.00f, -3190.00f, 274.52f),
                new(-1391.00f, -3262.00f, 282.41f),
                new(-1510.39f, -3053.88f, 286.30f),
                new(-1453.00f, -3335.00f, 298.10f),
                new(-1387.00f, -3342.00f, 291.24f),
                new(-1620.00f, -3176.00f, 310.03f),
                new(-1459.00f, -3262.00f, 290.32f),
                new(-1499.00f, -3126.00f, 279.18f),
            ],
            CTSpawns:
            [
                new(-2343.00f, 797.00f, 482.03f),
                new(-2275.00f, 842.00f, 482.03f),
                new(-2273.00f, 770.00f, 482.03f),
                new(-2190.00f, 817.00f, 482.04f),
                new(-2199.00f, 740.00f, 482.03f),
            ]
        ),
    };


    private class SpawnMarker
    {
        public Vector Origin = new();   // origin of marker rectangle
        public QAngle Angle = new();    // rotation of marker rectangle
        public CsTeam Team;             // team spawn belongs to (used for coloring)
        public readonly List<CBeam> Beams = new(); // beam entities for marker rectangle
    }

    public override void Load(bool hotReload)
    {
        RegisterListener<Listeners.OnMapStart>(OnMapStart);
        RegisterListener<Listeners.OnPlayerButtonsChanged>(OnPlayerButtonsChanged);

        // covers hot plugin reload not rebuilding markers
        if (hotReload)
        {
            Server.NextFrame(BuildMarkers);
        }
    }

    public override void Unload(bool hotReload)
    {
        ClearMarkers();
    }

    private void OnMapStart(string mapName)
    {
        Server.NextFrame(BuildMarkers);
    }

    [GameEventHandler]
    public HookResult OnRoundStart(EventRoundStart @event, GameEventInfo info)
    {
        BuildMarkers();
        return HookResult.Continue;
    }

    /// <summary>
    /// builds markers by using the hardcoded spawn coordinates found in `PremierSpawns`
    /// !note: currently the angle is zeroed out for the spawnmarker, as that data is not included in the `PremierSpawns` hashmap.
    /// </summary>
    private void BuildPremierMarkers(string Map, CsTeam team)
    {
        var spawns = team == CsTeam.Terrorist ? PremierSpawns[Map].TSpawns : PremierSpawns[Map].CTSpawns;
        foreach (var spawn in spawns)
        {
            var origin = new Vector(spawn.X, spawn.Y, spawn.Z);

            // !note: in the future, this could be accompanied by a direction vector using getpos for each spawn ingame and gathering the angle data
            var angle = new Vector(0.0f, 0.0f, 0.0f);

            AddMarker(
                new SpawnMarker{
                    Origin = new Vector(origin.X, origin.Y, origin.Z),
                    Angle = new QAngle(angle.X, angle.Y, angle.Z),
                    Team = team
                }
            );
        } 
    }

    /// <summary>
    /// builds markers by searching map entities for listed t/ct spawns
    /// spawns can be found using the entitiy names:
    /// - "info_player_terrorist"
    /// - "info_player_counterterrorist"
    /// </summary>
    private void BuildMarkersFromDesignerName(string DesignerName, CsTeam team)
    {
        foreach (var spawn in Utilities.FindAllEntitiesByDesignerName<CBaseEntity>(DesignerName))
        {
            if (!spawn.IsValid) continue;
            
            var origin = spawn.AbsOrigin;
            var angle = spawn.AbsRotation;
            if (origin == null || angle == null) continue;
            
            AddMarker(
                new SpawnMarker{
                    Origin = new Vector(origin.X, origin.Y, origin.Z),
                    Angle = new QAngle(angle.X, angle.Y, angle.Z),
                    Team = team
                }
            );
        }
    }

    /// <summary>
    /// build the spawn markers, either from:
    /// - hardcoded premier coordinates if server's map is in hashmap
    /// - map spawn info entities otherwise
    /// </summary>
    private void BuildMarkers()
    {
        ClearMarkers();

        if(PremierSpawns.ContainsKey(Server.MapName))
        {
            Logger.LogInformation("[SpawnMarkers] \"{0}\" has available hardcoded premier markers to be built.", Server.MapName);
            BuildPremierMarkers(Server.MapName, CsTeam.Terrorist);
            BuildPremierMarkers(Server.MapName, CsTeam.CounterTerrorist);
        } 
        else
        {
            Logger.LogInformation("[SpawnMarkers] \"{0}\" not found in premier markers. generating spawn markers from map file.", Server.MapName);
            BuildMarkersFromDesignerName("info_player_terrorist", CsTeam.Terrorist);
            BuildMarkersFromDesignerName("info_player_counterterrorist", CsTeam.CounterTerrorist);
        }

        Logger.LogInformation("[SpawnMarkers] built {0} spawn markers.", _markers.Count);
    }

    private void AddMarker(SpawnMarker spawn)
    {
        // get color from spawn team (orange/yellow for terrorist, blue for ct)
        var color = spawn.Team == CsTeam.Terrorist ? Color.FromArgb(255, 235, 150, 40) : Color.FromArgb(255, 90, 150, 255);
        
        // get half size because rectangle is being built from origin
        var rectHalfSize = MarkerRectSize / 2;
        
        var corners = new[]
        {
            new Vector(spawn.Origin.X - rectHalfSize, spawn.Origin.Y - rectHalfSize, spawn.Origin.Z + RectHeight),
            new Vector(spawn.Origin.X + rectHalfSize, spawn.Origin.Y - rectHalfSize, spawn.Origin.Z + RectHeight),
            new Vector(spawn.Origin.X + rectHalfSize, spawn.Origin.Y + rectHalfSize, spawn.Origin.Z + RectHeight),
            new Vector(spawn.Origin.X - rectHalfSize, spawn.Origin.Y + rectHalfSize, spawn.Origin.Z + RectHeight),
        };

        // build out rectangle beams from origin
        for (int i = 0; i < corners.Length; i++)
        {
            var start = corners[i];
            var end = corners[(i + 1) % corners.Length];
            var beam = SpawnBeam(start, end, color);
            if (beam != null)
            {
                spawn.Beams.Add(beam);
            }
        }

        _markers.Add(spawn);
    }

    /// <summary>
    /// spawns point to point beam entity between `start` and `end`
    /// !note: look more into the counterstrikesource docs to find a way to make the beams opaque for better viewability in light
    /// </summary>
    private CBeam? SpawnBeam(Vector start, Vector end, Color color)
    {
        var beam = Utilities.CreateEntityByName<CBeam>("beam");
        if (beam == null) return null;

        beam.Teleport(start, new QAngle(0, 0, 0), new Vector(0, 0, 0));
        beam.DispatchSpawn();

        beam.BeamType = BeamType_t.BEAM_POINTS;

        beam.EndPos.X = end.X;
        beam.EndPos.Y = end.Y;
        beam.EndPos.Z = end.Z;

        beam.Width = MarkerThickness;
        beam.EndWidth = MarkerThickness;
        beam.Render = color;
        beam.RenderMode = RenderMode_t.kRenderNormal;

        Utilities.SetStateChanged(beam, "CBaseModelEntity", "m_clrRender");

        return beam;
    }

    private void ClearMarkers()
    {
        foreach (var marker in _markers)
        {
            foreach (var beam in marker.Beams)
            {
                if (beam != null && beam.IsValid)
                {
                    beam.Remove();
                }
            }
        }
        _markers.Clear();
    }

    /// <summary>
    /// teleports to available spawn marker origin if `interact/use` key is pressed while staring at the marker
    /// </summary>
    private void OnPlayerButtonsChanged(CCSPlayerController player, PlayerButtons pressed, PlayerButtons released)
    {
        if ((pressed & PlayerButtons.Use) == 0) return;
        if (!player.IsValid || !player.PawnIsAlive) return;

        var pawn = player.PlayerPawn.Value;
        if (pawn == null || !pawn.IsValid) return;

        var origin = pawn.AbsOrigin;
        var viewOffset = pawn.ViewOffset;
        var viewAngle = pawn.V_angle;
        if (origin == null || viewOffset == null || viewAngle == null) return;

        // get true eye position (even when ducking/floating)
        var eyePos = new Vector(origin.X + viewOffset.X, origin.Y + viewOffset.Y, origin.Z + viewOffset.Z);
        
        // get player forward vector
        var forward = ViewAngleToForward(viewAngle);

        // ray trace via forward vector for marker
        var closest = FindInteractedMarker(eyePos, forward);
        if (closest == null) return;

        // vertical nudge so player doesn't clip ground
        const float vNudge = 2f;

        // teleport to marker origin
        var teleportPos = new Vector(closest.Origin.X, closest.Origin.Y, closest.Origin.Z + vNudge);
        pawn.Teleport(teleportPos, closest.Angle, new Vector(0, 0, 0));
    }

    /// <summary>
    /// casts ray in the players forward vector direction, checking ray against marker rectangles. 
    /// !note: this ray trace is not affected by geometry, as it only checks against the marker rectangles.
    /// </summary>
    private SpawnMarker? FindInteractedMarker(Vector eyePos, Vector forward)
    {
        SpawnMarker? best = null;
        float bestDistance = float.MaxValue;

        foreach (var marker in _markers)
        {
            float planeZ = marker.Origin.Z + RectHeight;

            // cast ray is essentially parallel to plane
            if (MathF.Abs(forward.Z) < 0.0001f) continue;

            // get intersection distance
            float t = (planeZ - eyePos.Z) / forward.Z;

            // plane is behind camera or beyond const max interactable limit
            if (t <= 0f || t > MaxInteract) continue;

            // get the x and y when hitting the z plane
            float rayX = eyePos.X + forward.X * t;
            float rayY = eyePos.Y + forward.Y * t;

            // check if ray's x & y are within the marker rectangles dimensions
            var rectHalfSize = MarkerRectSize / 2;
            bool insideRect =
                rayX >= marker.Origin.X - rectHalfSize && rayX <= marker.Origin.X + rectHalfSize &&
                rayY >= marker.Origin.Y - rectHalfSize && rayY <= marker.Origin.Y + rectHalfSize;

            if (!insideRect) continue;

            // set closest out of all spawns
            if (t < bestDistance)
            {
                bestDistance = t;
                best = marker;
            }
        }

        return best;
    }

    /// <summary>
    /// simple function to return a forward direction vector from a view angle
    /// </summary>
    private static Vector ViewAngleToForward(QAngle viewAngle)
    {
        float yaw = viewAngle.Y * (MathF.PI / 180f);
        float pitch = viewAngle.X * (MathF.PI / 180f);
        return new Vector(
            MathF.Cos(yaw) * MathF.Cos(pitch),
            MathF.Sin(yaw) * MathF.Cos(pitch),
            -MathF.Sin(pitch)
        );
    }
}