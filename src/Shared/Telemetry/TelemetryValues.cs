using TURZX.StarCitizen.Bridge.Telemetry;

namespace TURZX.StarCitizen.Bridge;

/// <summary>Flattens one telemetry frame into named values that display templates can use ({speed}, {shield}, …).</summary>
internal static class TelemetryValues
{
    // The game sends float.MaxValue when an altitude is not available.
    private const float NoValue = 1e30f;

    // Fuel per ship: reset when the ship changes.
    private static string? fuelShip;
    // The frame has the 5.0 header/game blocks (then "left out" means "not there", not "0").
    private static bool frameIs50;
    private static bool quantumSeen;
    private static double h2Max, qtMax;

    // Quantum travel progress: the largest remaining distance seen for the current destination.
    private static string? qtDestination;
    private static double qtStartDistance;

    // SC 5.0: the tracked contract's details come only once per revision (then the field is left out): keep them.
    private static uint? contractRevision;
    private static ContractDetails? contractDetails;

    /// <summary>Names of the shield faces in the order SC sends them. Official (types.proto of cig-oss/
    /// sc-stardeck-plugin): Front, Back, Left, Right; 1 entry = bubble, 2 = front/back, 4 = quadrants.</summary>
    private static string[] FaceNames(int count) => count switch
    {
        2 => ["front", "back"],
        4 => ["front", "back", "left", "right"],
        _ => [],
    };

    public static Dictionary<string, object> From(TelemetryStreamResponse? frame, string state, string? lastEvent)
    {
        var v = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { ["state"] = state };
        if (lastEvent is not null) v["event"] = lastEvent;
        if (frame is null) return v;

        frameIs50 = frame.Header is not null || frame.Game is not null;
        if (frame.Actor?.State?.TrackedContract is null) { contractRevision = null; contractDetails = null; }
        AddVehicle(v, frame.Vehicle?.State);
        AddWeapons(v, frame.Weapons);
        AddActor(v, frame.Actor);
        AddGame(v, frame.Game);
        return v;
    }

    private static void AddVehicle(Dictionary<string, object> v, VehicleState? s)
    {
        if (s is null) return;
        v["ship"] = s.Name;
        v["ship_class"] = s.ClassName;
        v["maker"] = s.Manufacturer;
        v["vehicle_type"] = s.Type.ToString();
        v["lights"] = s.LightsEnabled;
        // 0-1 (1 = undamaged); left out when the game has no health source for the vehicle. 0 is a real value.
        if (s.HasHealth) v["hull"] = (double)Math.Clamp(s.Health, 0f, 1f);
        if (s.Shields is { } shields)
        {
            v["shield"] = (double)shields.Level;
            // SC 5.0: one value per shield face (0-1). shield_f1… always, shield_front/back/left/right when the
            // count says which faces they are (2 or 4).
            int count = shields.Faces.Count;
            if (count > 0)
            {
                v["shield_faces"] = (long)count;
                string[] names = FaceNames(count);
                for (int f = 0; f < count; f++)
                {
                    v[$"shield_f{f + 1}"] = (double)shields.Faces[f];
                    if (f < names.Length) v["shield_" + names[f]] = (double)shields.Faces[f];
                }
            }
        }
        if (s.MasterMode is { } mode)
        {
            v["mode"] = mode.Mode switch
            {
                VehicleMasterMode.Navigation => "NAV",
                VehicleMasterMode.Scm => "SCM",
                VehicleMasterMode.Stealth => "STEALTH",
                _ => "-",
            };
            v["spooled"] = mode.Spooled;
        }
        if (s.Doors is { } doors)
        {
            v["doors"] = doors.OpenState.ToString().ToUpperInvariant();
            v["locked"] = doors.LockState == VehicleDoorState.Types.DoorLockState.Locked;
        }
        if (s.Annunciators is { } a)
        {
            v["warnings"] = Warnings(a, 3);
            v["warnings_major"] = Warnings(a, 5);
            v["warnings_minor"] = Warnings(a, 3, 4);
            // Each cockpit light on its own (0-2 off, 3 minor flashing, 4 minor, 5 major flashing, 6 major).
            foreach ((string name, VehicleAnnunciator.Types.AnnunciatorState state) in Lights(a))
                v["ann_" + name] = (long)state;
        }
        if (s.Power is { } p)
        {
            v["power"] = p.Powerplants;
            v["engines"] = p.Engines;
            v["weapons_power"] = p.Weapons;
            v["shields_power"] = p.ShieldGenerators;
        }

        string shipKey = s.ClassName + "|" + s.Name;
        if (shipKey != fuelShip)
        {
            fuelShip = shipKey;
            quantumSeen = false;
            h2Max = qtMax = 0;
        }

        AddQuantum(v, s.QuantumTravel);

        if (s.Flight is not { } flight) return;
        if (flight.State is { } fs)
        {
            v["landed"] = fs.IsLanded;
            if (fs.HasGear) v["gear"] = Deployment(fs.Gear);
            if (fs.HasVtol) v["vtol"] = Deployment(fs.Vtol);
            if (fs.HasTransformation) v["transform"] = Deployment(fs.Transformation);
        }
        if (flight.Settings is { } set)
        {
            if (set.IfcsCoupled is { } c) v["coupled"] = c.Active;
            if (set.IfcsCruiseMode is { } cr) v["cruise"] = cr.Active;
            if (set.IfcsGSafe is { } g) v["gsafe"] = g.Active;
            if (set.IfcsEsp is { } e) v["esp"] = e.Active;
            if (set.IfcsSpeedLimiter is { } l) v["limiter"] = l.Active;
            if (set.IfcsGravityCompensation is { } gc) v["gcomp"] = gc.Active;
            v["nightvision"] = set.FlightLightAmplification;
        }
        if (flight.Instruments is { } i)
        {
            v["speed"] = (double)i.Speed;
            v["h2"] = Fuel(i.HydrogenFuel, ref h2Max);
            v["h2_raw"] = (double)i.HydrogenFuel;
            // Only spaceships have a quantum drive. 4.10 LIVE also sends 0 in some ships/states: only show it once
            // a real value came in for this ship.
            if (s.Type is VehicleType.Spaceship or VehicleType.Unspecified)
            {
                // 5.0 leaves the field out when the ship has no quantum fuel tank; 4.10 sent 0 instead.
                if (i.QuantumFuel > 0 || (i.HasQuantumFuel && frameIs50)) quantumSeen = true;
                if (quantumSeen)
                {
                    v["qt"] = Fuel(i.QuantumFuel, ref qtMax);
                    v["qt_raw"] = (double)i.QuantumFuel;
                }
            }
            v["vsi"] = (double)i.VerticalSpeedIndicator;
            v["heading"] = (double)i.Heading;
            v["density"] = (double)i.AtmosphericDensity;
            // 5.0 (PTU 13273298) leaves the altitude out where there is none (space).
            if (i.HasAltitude && i.Altitude < NoValue) v["alt"] = (double)i.Altitude;
            if (i.RadarAltitude < NoValue) v["radar_alt"] = (double)i.RadarAltitude;
            if (i.GMeter is { } gm) { v["g"] = (double)gm.Current; v["g_max"] = (double)gm.Max; }
            if (i.Boost is { } b) { v["boost"] = (double)b.Reserves; v["boosting"] = b.Engaged; }
        }
    }

    /// <summary>Fuel as 0-1. SC 5.0 documents it as 0.0 (empty) to 1.0 (full). For older builds, still judged from the
    /// largest value this ship has sent: up to 1 a fraction, up to 100 percent, above that an amount (relative to the
    /// fullest tank seen).</summary>
    private static double Fuel(float raw, ref double max)
    {
        double x = Math.Max(0, (double)raw);
        if (double.IsNaN(x)) return 0;
        max = Math.Max(max, x);
        return max <= 1.0001 ? Math.Min(x, 1) : max <= 100.5 ? x / 100 : x / max;
    }

    /// <summary>SC 5.0 quantum travel: qt_state, qt_spool, qt_calib (0-1), qt_dest, qt_eta (s), qt_dist (m),
    /// qt_progress (0-1, from the largest distance seen for this destination).</summary>
    private static void AddQuantum(Dictionary<string, object> v, VehicleQuantumTravel? q)
    {
        if (q is null) return;
        v["qt_state"] = q.State switch
        {
            QuantumTravelState.Off => "OFF",
            QuantumTravelState.Idle => "IDLE",
            QuantumTravelState.Aligning => "ALIGN",
            QuantumTravelState.Traveling => "TRAVEL",
            QuantumTravelState.Cooldown => "COOLDOWN",
            _ => "-",
        };
        v["qt_spool"] = Math.Clamp((double)q.SpoolRatio, 0, 1);
        v["qt_calib"] = Math.Clamp((double)q.CalibrationRatio, 0, 1);
        string? dest = q.Destination is { } d ? Place(d) : null;
        if (dest is not null) v["qt_dest"] = dest;
        if (q.HasEtaSeconds && q.EtaSeconds >= 0 && q.EtaSeconds < NoValue) v["qt_eta"] = Math.Round(q.EtaSeconds);
        if (q.HasRemainingDistanceM && q.RemainingDistanceM >= 0 && q.RemainingDistanceM < NoValue)
        {
            double dist = q.RemainingDistanceM;
            v["qt_dist"] = dist;
            if (dest != qtDestination) { qtDestination = dest; qtStartDistance = 0; }
            qtStartDistance = Math.Max(qtStartDistance, dist);
            if (qtStartDistance > 0) v["qt_progress"] = Math.Clamp(1 - dist / qtStartDistance, 0, 1);
        }
        else if (dest is null) qtDestination = null;
    }

    private static string? Place(LocationName n) =>
        n.DisplayName is { Length: > 0 } name ? name : n.Id is { Length: > 0 } id ? id : null;

    /// <summary>SC 5.0 game state and the debug info (only when "Game Telemetry Debug Info" is on in the options,
    /// sent once a second): fps, frame_ms, cpu_ms (main thread), render_ms, gpu_ms, vram_used/vram_budget (MB),
    /// ping (ms), loss (%), net_in/net_out (bit/s), server_fps, server_hitches, shard.</summary>
    private static void AddGame(Dictionary<string, object> v, GameFrame? game)
    {
        if (game is null) return;
        v["game_state"] = game.State switch
        {
            GameState.FrontEnd => "MENU",
            GameState.Loading => "LOADING",
            GameState.InGame => "INGAME",
            _ => "-",
        };
        v["menu_open"] = game.MenuOpen;
        if (game.GameMode is { Length: > 0 } gameMode) v["game_mode"] = gameMode;
        if (game.Debug is not { } d) return;
        v["fps"] = Math.Round(d.Fps, 1);
        v["frame_ms"] = Math.Round(d.FrameTimeMs, 1);
        v["cpu_ms"] = Math.Round(d.MainThreadMs, 1);
        v["render_ms"] = Math.Round(d.RenderThreadMs, 1);
        if (d.HasGpuMs) v["gpu_ms"] = Math.Round(d.GpuMs, 1);
        if (d.Vram is { } vram)
        {
            v["vram_used"] = (long)vram.UsedMb;
            if (vram.BudgetMb > 0) { v["vram_budget"] = (long)vram.BudgetMb; v["vram"] = (double)vram.UsedMb / vram.BudgetMb; }
        }
        if (d.Network is { } net)
        {
            v["ping"] = Math.Round(net.PingMs);
            v["loss"] = Math.Round(net.PacketLossPercent, 1);
            v["net_in"] = (long)net.BitsPerSecondIn;
            v["net_out"] = (long)net.BitsPerSecondOut;
        }
        if (d.Server is { } server)
        {
            v["server_fps"] = Math.Round(server.Fps, 1);
            v["server_hitches"] = (long)server.HitchCount;
        }
        if (d.HasShardName && d.ShardName.Length > 0) v["shard"] = d.ShardName;
        else if (d.HasShardId && d.ShardId.Length > 0) v["shard"] = d.ShardId;
    }

    private static void AddWeapons(Dictionary<string, object> v, WeaponsFrame? w)
    {
        if (w is null) return;
        if (!string.IsNullOrEmpty(w.PresetName)) v["preset"] = w.PresetName;
        if (w.Settings is { } ws)
        {
            v["gimbals"] = ws.GimbalsLocked;
            v["staggered"] = ws.StaggeredFire;
        }
        if (w.Weapons.Count > 0)
        {
            v["guns_ready"] = (long)w.Weapons.Count(x => x.ReadyToFire);
            v["guns"] = (long)w.Weapons.Count;
        }
        foreach (Countermeasures cm in w.Countermeasures)
        {
            if (cm.Type == Countermeasures.Types.CountermeasureType.Decoy) v["decoys"] = (long)cm.Amount;
            if (cm.Type == Countermeasures.Types.CountermeasureType.Noise) v["noise"] = (long)cm.Amount;
        }
    }

    private static void AddActor(Dictionary<string, object> v, ActorFrame? a)
    {
        if (a is null) return;
        if (a.Vitals is { } vit)
        {
            AddGauge(v, "hp", vit.Health);
            AddGauge(v, "o2", vit.Oxygen);
            AddGauge(v, "food", vit.Hunger);
            AddGauge(v, "water", vit.Thirst);
            if (vit.BodyTemperature is { } bt) v["body_temp"] = (double)bt.Current;
            v["heart"] = (double)vit.HeartRate;
            v["gravity"] = (double)vit.Gravity;
            v["pressure"] = (double)vit.Pressure;
            v["drunk"] = (long)vit.IntoxicationLevel;
        }
        if (a.State is { } st)
        {
            v["loco"] = st.Locomotion switch
            {
                ActorLocomotionState.OnFoot => "FOOT",
                ActorLocomotionState.Eva => "EVA",
                ActorLocomotionState.Seated => "SEAT",
                _ => "-",
            };
            v["role"] = st.CrewRole switch
            {
                ActorCrewRole.Pilot => "PILOT",
                ActorCrewRole.Gunner => "GUNNER",
                ActorCrewRole.Crew => "CREW",
                _ => "-",
            };
            if (!string.IsNullOrEmpty(st.SeatName)) v["seat"] = st.SeatName;
            v["uec"] = st.UecBalance;
            // SC 5.0 (PTU 13273298).
            if (st.HasOperatorMode) v["op_mode"] = OperatorMode(st.OperatorMode);
            if (st.PlayerName is { Length: > 0 } player) v["player"] = player;
            v["crimestat"] = (long)st.CrimeStat;
            if (st.Location is { } loc) AddLocation(v, loc);
            if (st.TrackedContract is { } tracked)
            {
                if (tracked.Details is { } details) { contractRevision = tracked.Revision; contractDetails = details; }
                // Details missing but same revision: keep the last ones. A new revision without details yet: wait.
                if (contractDetails is not null && contractRevision == tracked.Revision) AddContract(v, contractDetails);
            }
        }
        if (a.Environment is { } env)
        {
            v["ext_temp"] = (double)env.ExternalTemperature;
            v["radiation"] = (double)env.AmbientRadiationRate;
            v["air"] = env.BreathableAtmosphere;
        }
    }

    /// <summary>location (the most precise place, e.g. "Orison"), location_area (the one above, e.g. "Crusader"),
    /// location_path ("Stanton › Crusader › Orison"), jurisdiction, armistice.</summary>
    private static void AddLocation(Dictionary<string, object> v, ActorLocation loc)
    {
        string[] path = loc.Hierarchy.Select(Place).OfType<string>().ToArray();
        if (path.Length > 0)
        {
            v["location"] = path[^1];
            if (path.Length > 1) v["location_area"] = path[^2];
            v["location_path"] = string.Join(" › ", path);
        }
        if (loc.Jurisdiction is { } j && Place(j) is { } jurisdiction) v["jurisdiction"] = jurisdiction;
        v["armistice"] = loc.ArmisticeZone;
    }

    /// <summary>The tracked contract: mission, mission_giver, mission_goal, mission_done, mission_total,
    /// mission_left (seconds until it ends).</summary>
    private static void AddContract(Dictionary<string, object> v, ContractDetails c)
    {
        if (c.Title is { Length: > 0 } title) v["mission"] = title;
        else if (c.ContractId.Length > 0) v["mission"] = c.ContractId;
        if (c.GiverName is { Length: > 0 } giver) v["mission_giver"] = giver;
        if (c.CurrentObjective?.Text is { Length: > 0 } goal) v["mission_goal"] = goal;
        if (c.ObjectivesTotal > 0)
        {
            v["mission_done"] = (long)c.ObjectivesCompleted;
            v["mission_total"] = (long)c.ObjectivesTotal;
        }
        if (c.HasEndsAtUnixMs && c.EndsAtUnixMs > 0)
            v["mission_left"] = Math.Max(0, Math.Round((c.EndsAtUnixMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) / 1000.0));
    }

    private static string OperatorMode(ActorOperatorMode m) => m switch
    {
        ActorOperatorMode.Inactive => "-",
        ActorOperatorMode.Flight => "FLIGHT",
        ActorOperatorMode.Combat => "COMBAT",
        ActorOperatorMode.Turret => "TURRET",
        ActorOperatorMode.Missile => "MISSILE",
        ActorOperatorMode.Scanning => "SCAN",
        ActorOperatorMode.Mining => "MINING",
        ActorOperatorMode.QuantumNavigation => "QUANTUM",
        ActorOperatorMode.Refuel => "REFUEL",
        ActorOperatorMode.Salvage => "SALVAGE",
        _ => "-",
    };

    private static void AddGauge(Dictionary<string, object> v, string name, Gauge? g)
    {
        if (g is null) return;
        v[name + "_raw"] = (double)g.Current;
        if (g.Max > 0) v[name] = (double)(g.Current / g.Max);
    }

    private static string Deployment(VehicleComponentDeploymentState s) => s switch
    {
        VehicleComponentDeploymentState.Retracted => "UP",
        VehicleComponentDeploymentState.Deployed => "DOWN",
        VehicleComponentDeploymentState.Deploying or VehicleComponentDeploymentState.Retracting => "MOVING",
        _ => "-",
    };

    /// <summary>
    /// Short names of the cockpit warning lights in the given state range, e.g. "QDRV SHLD".
    /// States: 3/4 = minor (amber, e.g. weapons locked in an armistice zone), 5/6 = major (red).
    /// </summary>
    private static string Warnings(VehicleAnnunciator a, int from, int to = 6) =>
        string.Join(' ', Lights(a).Where(l => (int)l.State >= from && (int)l.State <= to).Select(l => l.Name));

    /// <summary>The cockpit warning lights in cockpit order.</summary>
    public static readonly string[] LightNames = ["PWR", "WPN", "THR", "SHLD", "COOL", "QDRV", "RADR", "PROX", "HIT", "MISL"];

    private static (string Name, VehicleAnnunciator.Types.AnnunciatorState State)[] Lights(VehicleAnnunciator a) =>
    [
        ("PWR", a.Pwr), ("WPN", a.Wpn), ("THR", a.Thr), ("SHLD", a.Shld), ("COOL", a.Cool),
        ("QDRV", a.Qdrv), ("RADR", a.Radr), ("PROX", a.Prox), ("HIT", a.Hit), ("MISL", a.Misl),
    ];

    public static string EventName(GameEvent.Types.GameEventType type) => type switch
    {
        GameEvent.Types.GameEventType.ActorSpawn => "SPAWN",
        GameEvent.Types.GameEventType.ActorDead => "DEAD",
        GameEvent.Types.GameEventType.ActorEnterSeat => "ENTER SEAT",
        GameEvent.Types.GameEventType.ActorLeaveSeat => "LEAVE SEAT",
        GameEvent.Types.GameEventType.ActorRespawn => "RESPAWN",
        GameEvent.Types.GameEventType.ActorDowned => "DOWNED",
        _ => type.ToString().ToUpperInvariant(),
    };
}
