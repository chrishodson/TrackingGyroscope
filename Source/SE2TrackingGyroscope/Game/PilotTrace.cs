using System.Reflection;
using Keen.Game2.Client.GameSystems.CameraSystems.Modes;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.Game2.Simulation.WorldObjects.Shared.Movement;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.DCS.Components;
using Keen.VRage.Input;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

internal static partial class SteeringDrive
{
    private static Feature? pilotTrace;
    private static FieldInfo? traceSeat;
    private static PilotWindow window = new();
    private static List<string>? pilotRows;
    private static long attemptId;
    private static volatile bool traceBroken;
    [ThreadStatic] private static DispatchSample? dispatch;

    private sealed class DispatchSample(string source, string device, ControlActivation edge, Vector3 raw)
    {
        internal bool Observed;
        public override string ToString() => $"source={source} control={device} edge={edge} rawPYR={raw}";
    }

    internal static void DeclarePilotTrace()
    {
        Log.Write($"Pilot input capture requested={Options.Diagnostics && Options.PilotDiagnostics}");
        pilotTrace = Feature.Define("PilotInputTrace", f =>
        {
            traceSeat = f.NeedField(typeof(CockpitInputHandlerComponent), "_observedBlock");
            f.NeedField(typeof(InputContext), "_handlers");
            f.Prefix(typeof(InputContext), "Dispatch", typeof(SteeringDrive), nameof(DispatchStart));
            f.Postfix(typeof(InputContext), "Dispatch", typeof(SteeringDrive), nameof(DispatchEnd));
        }, feature);
    }

    // Scope the action to its synchronous handler. Never sample the keyboard,
    // pointer or other actions. Values are at dispatch, before ApplySettings.
    private static void DispatchStart(InputActionDefinition action, InputControl control,
        ControlActivation activation, Dictionary<InputActionDefinition,(Delegate, ControlActivationFlags)> ____handlers,
        out DispatchSample? __state)
    {
        __state = dispatch;
        dispatch = null;
        if (!Options.PilotDiagnostics || !Options.Diagnostics || traceBroken || pilotTrace?.On != true || !Hooks.InCockpit) return;
        try
        {
            if (!____handlers.TryGetValue(action, out var h) ||
                ((int)h.Item2 & (1 << (int)activation)) == 0) return;
            string? source;
            if (h.Item1.Target is CockpitInputHandlerComponent seat && Hooks.CurrentCockpit(seat))
            {
                var d = seat.Definition;
                source = action == d.YawPitchAnalog ? "analog" :
                    action == d.LookLeft ? "left" : action == d.LookRight ? "right" :
                    action == d.LookUp ? "up" : action == d.LookDown ? "down" :
                    action == d.RollLeft ? "rollLeft" : action == d.RollRight ? "rollRight" : null;
            }
            else if (h.Item1.Target is ThirdPersonCameraComponent camera && action == camera.Definition.FreeLookDelta)
                source = "freeLookDelta";
            else return;
            if (source == null) return;
            bool active = activation is ControlActivation.Start or ControlActivation.ValueChange;
            Vector3 raw;
            if (control is InputControl<Vector2> pair)
            {
                var v = active ? pair.ValueOverride ?? pair.Value : default;
                raw = new(v.Y, v.X, 0);
            }
            else if (control is InputControl<float> axis)
            {
                float v = active ? axis.ValueOverride ?? axis.Value : 0;
                raw = source switch
                {
                    "left" => new(0,-v,0), "right" => new(0,v,0),
                    "up" => new(-v,0,0), "down" => new(v,0,0),
                    "rollLeft" => new(0,0,-v), _ => new(0,0,v)
                };
            }
            else return;
            lock (Sync)
            {
                if (!window.Observe(raw != Vector3.Zero)) return;
                pilotRows ??= new();
                dispatch = new(source, control.GetType().Name, activation, raw);
            }
        }
        catch (Exception e) { PilotTraceError(e); }
    }

    private static void DispatchEnd(DispatchSample? __state)
    {
        var sample = dispatch;
        dispatch = __state;
        if (sample is not { Observed: false }) return;
        lock (Sync)
        {
            try
            {
                if (window.Take()) AppendPilot($"{sample} clientWrite=False processedPYR=unobserved decision=none");
            }
            catch (Exception e) { PilotTraceError(e); }
        }
    }

    // Called under Sync at the real Pilot decision. The control postfix
    // follows the native grid write. A reticle poll is not another write.
    private static void TraceDecision(string stage, MovementInputs data, PilotDecision decision, DrivePhase before)
    {
        if (pilotRows == null || traceBroken || (stage is "control" or "skipped" && dispatch == null)) return;
        try
        {
            var sample = stage is "control" or "skipped" ? dispatch : null;
            if (sample != null) sample.Observed = true;
            var processed = new Vector3(data.Pitch, data.Yaw, data.RollRight - data.RollLeft);
            if (stage == "reticle") window.Observe(processed != Vector3.Zero);
            if (!window.Take()) return;
            AppendPilot($"stage={stage} {sample?.ToString() ?? "source=poll"} processedPYR={processed} " +
                $"rollLR={data.RollLeft:R},{data.RollRight:R} clientWrite={stage == "control"} " +
                $"deadband={Options.Deadband} override={decision != PilotDecision.None} decision={decision} phase={before}->{Gate.Phase} pending={Gate.Pending}");
        }
        catch (Exception e) { PilotTraceError(e); }
    }

    private static void AppendPilot(string details)
    {
        var seat = Hooks.TraceCockpit is { } handler ? traceSeat?.GetValue(handler) as CubeBlockComponent : null;
        bool? tag = seat?.Data.Has<FreeLookActiveTag>();
        bool? held = seat != null && seat.Data.TryGet<ThirdPersonFreeLookData>(out var look) ? look.InputHeld : null;
        Vector3? rotation = seat?.Grid is { } grid && grid.Data.TryGet<ControlData>(out var c) ? c.Rotation : null;
        pilotRows!.Add($"update={clientUpdate} seq={window.Count} ms={Environment.TickCount64} pose={poseId} " +
            $"freeLook={tag} held={held} {details} gridRotation={rotation}");
    }

    // Completion of the client-side native flight calculation, distinct from
    // server receipt, solver execution or physical response.
    private static void TraceReticleResult(CubeBlockComponent block, bool ran)
    {
        if (pilotRows == null || traceBroken || !window.Take()) return;
        try
        {
            var target = block.Grid.Data.Get<TargetControlData>().TargetOrientation;
            pilotRows.Add($"update={clientUpdate} seq={window.Count} ms={Environment.TickCount64} " +
                $"stage=reticleResult nativeRan={ran} clientTarget={target}");
        }
        catch (Exception e) { PilotTraceError(e); }
    }

    private static void EndPilotTraceTick()
    {
        if (Options.PilotDiagnostics && Options.Diagnostics && pilotTrace?.On == true &&
            window.EndTick()) FlushPilot("window");
    }

    private static void EndPilotSeat()
    {
        FlushPilot("seat exit");
        window = new();
    }

    private static void FlushPilot(string reason)
    {
        if (pilotRows is not { } rows) return;
        pilotRows = null;
        long id = ++attemptId;
        string header = $"[Pilot {id}] attempt={window.Attempt} rows={rows.Count} ticks={window.Tick} end={reason}";
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                Log.Write(header);
                foreach (string line in rows) Log.Write($"[Pilot {id}] {line}");
            }
            catch (Exception e) { PilotTraceError(e); }
        });
    }

    private static void PilotTraceError(Exception e)
    {
        if (traceBroken) return;
        traceBroken = true;
        Log.Write($"[Pilot] diagnostics unavailable: {e.GetType().Name}");
    }
}
