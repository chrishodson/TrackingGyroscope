using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using SE2TrackingGyroscope;
using SE2TrackingGyroscope.Game;

// Resolve math types in place, without copying game DLLs to the test folder.
var game = Path.GetFullPath(args.Single());
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var path = Path.Combine(game, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
CheckPoses();
CheckSteering();
CheckGridCoordination();
CheckImpulseOwnership();
NativeImpulseChecks.Run(game, Check);
CheckPilotTrace();
CheckPilotIntent();
CheckTargetHandoff();
CheckThirdPersonFollow();
CheckTraceWindow();
CheckDiagnosticWindows();
CheckOrientationTrace();
CheckFeedback();
CheckProjection();
CheckHudLifecycle();
CheckFocus();
CheckLayout();
CheckDetection();
CheckSessionCleanup();
CheckAccess();

[MethodImpl(MethodImplOptions.NoInlining)]
static void CheckThirdPersonFollow()
{
    static bool Same(Quaternion? value, Quaternion expected)
    {
        if (value is not { } q) return false;
        var d = Quaternion.Inverse(expected)*q;
        return Math.Abs(d.X)+Math.Abs(d.Y)+Math.Abs(d.Z) < .00002f && Math.Abs(Math.Abs(d.W)-1)<.00002f;
    }
    // Live 0.0.6d view 3, frames 1907 and 2017. Native target remained
    // almost fixed while the cockpit turned through about eight degrees.
    Quaternion a = new(.6996408f,.17144261f,-.25168243f,.6463483f);
    Quaternion b = new(.6979767f,.12151948f,-.21139286f,.67333096f);
    Quaternion target = new(-.6996401f,-.17144158f,.25168175f,-.6463497f);
    Quaternion seatA = new(-.056738123f,-.951758f,-.037683487f,.29919457f);
    Quaternion seatB = new(-.063550085f,-.96966094f,-.017427146f,.23540458f);
    var mount = Quaternion.Inverse(a)*seatA;
    var follow = new CameraFollow();
    Check(follow.Step(a,target,true,true,false)==null, "Initial follow sample makes no camera jump");
    var moved = follow.Step(b,target,true,true,false);
    Check(moved.HasValue && Same(moved.Value*mount,seatB), "Replay 006d turn through native relative cockpit orientation");
    Check(follow.Step(b,moved!.Value,true,true,false)==null,"Stationary frame never repeats the correction");

    var offset = Quaternion.CreateFromAxisAngle(Vector3.UnitX,.15f)*Quaternion.CreateFromAxisAngle(Vector3.UnitZ,.22f);
    var c = Quaternion.CreateFromAxisAngle(Vector3.UnitY,.32f)*b;
    follow.Reset();
    follow.Step(a,a*offset,true,true,false);
    var first = follow.Step(b,a*offset,true,true,false);
    Check(Same(first,b*offset) && Same(follow.Step(c,first!.Value,true,true,false),c*offset),
        "Preserve noncommuting pitch and roll offset across turns");
    Check(follow.Step(b,c*offset,true,true,true)==null && follow.Step(a,c*offset,true,true,true)==null,
        "Free look blocks target writes while the grid moves");
    Check(Same(follow.Step(b,c*offset,true,true,false),b*offset),
        "Rejoin the craft on free-look release without integrating twice");
    Check(CameraFollow.Supported(true,0,false,true) && !CameraFollow.Supported(true,1,false,true) &&
        !CameraFollow.Supported(true,0,null,true) && !CameraFollow.Supported(true,0,true,true) &&
        !CameraFollow.Supported(false,0,false,true) && !CameraFollow.Supported(true,0,false,false),
        "Exclude alternate modes, absent third-person controller, inside view, other seat and inoperable target");
    Check(follow.Step(a,b*offset,true,false,false)==null && follow.Step(c,b*offset,true,true,false)==null,
        "Mode changes discard previous motion");
    Check(follow.Step(b,c,false,true,false)==null && follow.Step(a,target,true,true,false)==null,
        "Disengagement discards the old orientation before rearming");
    Check(follow.Step(default,target,true,true,false)==null && follow.Step(a,default,true,true,false)==null,
        "Invalid attitudes never produce follow updates");
    foreach (string reason in new[]{"Pilot disabled","Manual takeover","Detector or target lost"})
    {
        follow.Reset();
        follow.Step(a,target,true,true,false);
        var release = new AttitudeHandoff();
        release.Begin(true,false,reason);
        var delta = reason=="Manual takeover" ? Quaternion.CreateFromAxisAngle(Vector3.UnitX,.03f) : Quaternion.Identity;
        var pilot = release.Seed(b)*delta;
        release.ObservePilot(pilot);
        Check(follow.Step(b,target,false,true,false)==null && Same(release.Resolve(b,target),b*delta),
            $"{reason} keeps handoff exclusive and processes the pilot delta once");
    }
}

static void CheckDiagnosticWindows()
{
    var edges = new ShortcutEdges();
    Check(!edges.Observe(false) && edges.Observe(true) && edges.Current == 1, "First sampled steering press");
    Check(!Enumerable.Range(0, 600).Any(_ => edges.Observe(true)), "Held steering key produces no repeated events");
    Check(edges.Observe(false) && edges.Current == 1 && !edges.Observe(false), "Release shares press ID exactly once");
    Check(edges.Observe(true) && edges.Current == 2 && edges.Observe(false) && edges.Current == 2, "Next toggle has distinct ID");
    var view = new ViewWindow<int>();
    Check(!view.Rows().Any(), "Empty view window");
    for (int i=0; i<120; i++) view.Push(i);
    Check(view.Rows().SequenceEqual(Enumerable.Range(0,120)), "Short turn retains all matched frames in order");
    for (int i=120; i<10003; i++) view.Push(i);
    Check(view.Rows().SequenceEqual(Enumerable.Range(0,72).Concat(Enumerable.Range(10003-48,48))),
        "Long turn bounds camera export while preserving onset and release");
}

[MethodImpl(MethodImplOptions.NoInlining)]
static void CheckTargetHandoff()
{
    const double dt = 1d / 60;
    static SteeringGate Ready()
    {
        var gate = new SteeringGate();
        gate.Arm(1, true);
        for (int i = 0; i < 30; i++) gate.Tick(null, false, false, true, dt);
        return gate;
    }
    static TorqueRoute Live(SteeringGate gate) => gate.Consume(true, true, false, true);

    // Reproduce the non-precise DCS buffer. Removal sees the original slot only.
    // A native addition queued while absent survives a subsequent TryRemoveFrom.
    static bool SlotAfter(bool present, bool vanillaRan, bool rateRan, bool nearZero)
    {
        bool queuedAdd = vanillaRan && !present;
        if (rateRan && nearZero) return queuedAdd;
        return present || queuedAdd || rateRan;
    }
    // Recorded world rates and grid orientations from the first rebound in 0.0.6a.
    var samples = new (int Tick, double Error, Quaternion Q, Vector3 Actual, Vector3 Desired)[]
    {
        (186, .450175, new(.6792493f,.033321086f,-.25907016f,.6858518f),
            new(-.00012903675f,.000009377094f,-.00028099728f),
            new(-.00012387320f,.00001762212f,-.00028274560f)),
        (187, .450173, new(.6792487f,.033319257f,-.25907186f,.68585193f),
            new(-.0001289832f,.0000093732015f,-.0002808807f),
            new(-.00012382173f,.000017614815f,-.00028262831f)),
        (188, .636496, new(.68012816f,.033585127f,-.25980884f,.6846876f),
            new(.17253087f,.05923938f,-.078661755f),
            new(.15156018f,.052048526f,-.06915350f))
    };
    var gate = Ready();
    var controller = new RateController();
    for (int i=0; i<15; i++)
        controller.Step(default,new(0,0,-1),new(0,1,0),new(0,0,-1),default,1,dt);
    Check(controller.Settled, "Qualify hold before replaying the historical near-zero handoff");
    bool oldSlot = true, slot = true;
    foreach (var s in samples)
    {
        var inv = Quaternion.Inverse(s.Q);
        bool zero = Vector3.IsZero(Vector3.Transform(s.Desired, inv) - Vector3.Transform(s.Actual, inv));
        Check(zero == (s.Tick != 188), $"Native IsZero predicate on captured tick {s.Tick}");
        double angle = s.Error * RateController.Rad;
        var plan = controller.Step(default, new(0,0,-1), new(0,1,0),
            new(Math.Sin(angle),0,-Math.Cos(angle)), default, 1, dt);
        bool retained = s.Error < .5;
        Check(plan.HasValue && plan.Value.Settled == retained && (plan.Value.Desired.Length()==0)==retained,
            $"Hold below 0.5 degrees and correct the historical excursion at tick {s.Tick}");
        gate.Tick(null, false, false, true, dt);
        var route = Live(gate);
        oldSlot = SlotAfter(oldSlot, true, true, zero);
        slot = SlotAfter(slot, route != TorqueRoute.Rate, route == TorqueRoute.Rate, zero);
        Check(route == TorqueRoute.Rate && !gate.Pending && Live(gate) == TorqueRoute.Vanilla,
            $"Exactly one rate decision on tick {s.Tick}, including zero corrections");
        if (s.Tick == 186) Check(!oldSlot && !slot, "186 removes the existing impulse");
        if (s.Tick == 187) Check(oldSlot && !slot, "187 only the old postfix leaks a queued native addition into 188");
        if (s.Tick == 188) Check(slot, "188 recorded nonzero braking request still reaches rate solver");
    }
    // A stationary next tick without the recorded external kick must stay quiet.
    Check(!SlotAfter(false, false, true, true), "Repeated zero commands never restore a vanilla impulse");
    gate = Ready();
    Check(gate.Consume(false,true,false,true) == TorqueRoute.Vanilla &&
        gate.Consume(true,false,false,true) == TorqueRoute.Vanilla && gate.Pending && Live(gate)==TorqueRoute.Rate,
        "Unrelated grid or scene leaves the piloted grid's authorization intact");
    gate = Ready();
    Check(gate.Consume(true,true,true,true)==TorqueRoute.Observe && !gate.Pending &&
        Live(gate)==TorqueRoute.Vanilla, "Dry run observes once and cannot suppress vanilla");
    gate = Ready();
    Check(gate.Consume(true,true,false,false)==TorqueRoute.Vanilla && !gate.Pending,
        "Invalid authority revokes an issued command");
    foreach (var reason in new[]{"Off","Target lost","Ownership lost"})
    {
        gate = Ready();
        gate.Stop(reason);
        Check(!gate.Pending && gate.Owner == null && Live(gate)==TorqueRoute.Vanilla &&
            !gate.Tick(null,false,false,true,dt), $"Return to vanilla after {reason} until rearmed");
    }
    // 0.0.6b manual takeover at tick 338. These attitudes differ by 22.87264 degrees.
    Quaternion ship = new(.6713696f,.024008237f,-.2722851f,.6888739f);
    Quaternion old = new(-.6277787f,-.17726077f,.38619316f,-.6521714f);
    double gap = 2 * Math.Acos(Math.Abs((Quaternion.Inverse(ship)*old).W)) / RateController.Rad;
    Check(Math.Abs(gap-22.87)<.01, "Recorded heading mismatch");
    var handoff = new AttitudeHandoff();
    foreach (string exit in new[]{"Pilot disabled","Manual takeover","Detector or target lost","No valid target","Gyro offline"})
    {
        gate = Ready();
        if (exit == "Manual takeover") gate.Tick(null,true,false,true,dt);
        else gate.Stop(exit);
        handoff.Begin(true,false,gate.Reason);
        Check(!gate.Pending && gate.Owner == null && Live(gate)==TorqueRoute.Vanilla &&
            handoff.NeedsSeed && handoff.Resolve(ship,old).Equals(ship), $"{exit} server first, zero stale demand");
        var seed = handoff.Seed(ship);
        Check(seed.Equals(ship) && !handoff.NeedsSeed, $"{exit} seeds once");
        var pilot = exit == "Manual takeover" ? seed*Quaternion.CreateFromAxisAngle(Vector3.UnitX,.04f) : seed;
        handoff.ObservePilot(pilot);
        Check(handoff.Resolve(ship,old).Equals(pilot) && handoff.Resolve(ship,old).Equals(pilot),
            $"{exit} pass native delta through once even during delayed delivery");
        Check(handoff.Resolve(ship,pilot).Equals(pilot) && !handoff.Pending &&
            handoff.Resolve(ship,old).Equals(old), $"{exit} release on native delivery");
        for (int i=0;i<180;i++)
            if (gate.Tick(null,false,false,true,dt)) throw new InvalidOperationException($"Rearmed after {exit}");
        Check(gate.Phase==DrivePhase.Off && gate.Arm(1,true), $"{exit} neutral and recovered detector require explicit arming");
        handoff.Begin(true,true,exit);
        Check(!handoff.Pending && handoff.Resolve(ship,old).Equals(old), $"{exit} dry run remains vanilla");
        handoff.Begin(false,false,exit);
        Check(!handoff.Pending, $"{exit} no release write without previous ownership");
    }
    handoff.Begin(true,false,"Grid access lost");
    Check(!handoff.Pending, "No handoff writes with lost authority");
    foreach (var axis in new[]{Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ,-Vector3.UnitZ})
    {
        handoff.Begin(true,false,"Manual takeover");
        var input = handoff.Seed(ship)*Quaternion.CreateFromAxisAngle(axis,.015f);
        handoff.ObservePilot(input);
        Check(handoff.Resolve(ship,input).Equals(input) && !handoff.Pending,
            $"Client first, preserve takeover input {axis}");
    }
    {
        const DrivePhase phase = DrivePhase.Interface;
        gate = Ready();
        gate.Hold(phase);
        Check(!gate.Pending && Live(gate)==TorqueRoute.Vanilla, $"{phase} cancels before computation");
        for (int i=0;i<30;i++) gate.Tick(null,false,false,false,dt);
        Check(Live(gate)==TorqueRoute.Vanilla && gate.Tick(null,false,false,true,dt) &&
            Live(gate)==TorqueRoute.Rate, $"{phase} requires neutral delay and new validation");
    }
}

[MethodImpl(MethodImplOptions.NoInlining)]
static void CheckPilotIntent()
{
    var intent = new PilotIntent();
    Check(PilotIntent.Looking(false,true) && PilotIntent.Looking(true,null) && !PilotIntent.Looking(true,false),
        "Hold state distinguishes active free-look from a retained camera offset");
    PilotDecision Read(long tick, double yaw, double pitch = 0, bool digital = false,
        bool poll = true, bool looking = false, bool focused = true, double left = 0, double right = 0)
        => intent.Evaluate(tick, poll, digital, looking, focused, pitch, yaw, left, right, .02);
    const PilotDecision quiet = PilotDecision.None;
    const PilotDecision key = PilotDecision.Digital;
    const PilotDecision turn = PilotDecision.Accumulated;
    Check(Enumerable.Range(0,5).All(i => Read(i,.0036)==quiet) && Read(5,.0036)==turn,
        "Gradual coherent yaw crosses on the sixth sample");
    intent.Reset();
    PilotDecision Angular(long tick, double yaw) =>
        intent.Evaluate(tick,true,false,false,true,0,yaw,0,0,.02,.0015/.0002);
    Check(Angular(1,.00152)==quiet && Angular(2,.00152)==turn &&
        Angular(3,.00272)==PilotDecision.Immediate, "Angular mode uses equivalent mouse travel");
    Check(Enumerable.Range(4,60).All(i => Angular(i,0)==quiet),
        "Translation without rotation keeps pilot gate neutral");
    Check(Read(19502,.015f,digital:true,poll:false)==key && Read(19506,0)==quiet,
        "Right Arrow accepted at control write before reticle, release neutral");
    Check(Read(1,0,-.015,digital:true,poll:false)==key && Read(2,0,.015,digital:true,poll:false)==key &&
        Read(3,-.015,digital:true,poll:false)==key && Read(4,0,left:1,poll:false)==key &&
        Read(5,0,right:1,poll:false)==key, "All digital directions bypass analog deadband");
    Check(Read(6,0,digital:true,poll:false)==key, "Opposing flight inputs cannot mask a digital press");
    Check(Read(7,-.0204,poll:false)==PilotDecision.Immediate && Read(7,0,.03,poll:false)==PilotDecision.Immediate,
        "Large mouse movement acts before reticle");
    Check(Read(1880,.0114,-.0012,poll:false)==quiet && Read(1880,.0114,-.0012)==quiet &&
        Read(1880,.0114,-.0012)==quiet && Read(1881,.0114,-.0012)==turn,
        "Measured small yaw crosses on second distinct tick without duplicate callback credit");
    intent.Reset();
    // First four native reticle samples of the captured mouse sweep (Pilot 6).
    Check(Read(1861,.0006)==quiet && Read(1862,.0042)==quiet && Read(1863,.0066000004,-.0006)==quiet &&
        Read(1864,.009)==quiet && Read(1865,.0096,-.0012)==turn, "Mouse ramp crosses at update 1865");
    intent.Reset();
    Check(Enumerable.Range(0,120).All(i=>Read(i, i%2==0 ? .0114 : -.0114)==quiet),
        "Alternating jitter never adds across reversals");
    Check(Enumerable.Range(120,120).All(i=>Read(i,.003,-.0006)==quiet),
        "Steady low drift cannot build travel outside the six-update window");
    Check(Enumerable.Range(240,120).All(i=>Read(i,0,looking:true)==quiet) &&
        Read(360,.03,looking:true)==quiet, "Camera-only samples and stale look deltas cannot disengage");
    Check(Read(400,.0114)==quiet && Read(401,.0114,looking:true)==quiet && Read(402,.0114)==quiet,
        "Free-look resets partial motion");
    Check(Read(403,.0114,focused:false)==quiet && Read(404,.0114)==quiet,
        "Focus loss resets partial motion");
    intent.Reset();
    Check(Read(405,.0114)==quiet && Read(407,.0114)==quiet && Read(408,0)==quiet && Read(409,.0114)==quiet,
        "Seat or phase reset, skipped updates and neutral input discard partial motion");
    Check(Read(410,0,.0114)==quiet && Read(411,0,.0114)==turn,
        "Independent pitch and yaw sums never combine");
    intent.Reset();
    Check(Enumerable.Range(0,4).All(i=>Read(i,-.0042)==quiet) && Read(4,-.0042)==turn,
        "Consistent negative yaw may use all five updates");
    foreach (bool digital in new[]{true,false})
    {
        intent.Reset();
        var gate = new SteeringGate();
        gate.Arm(1,true);
        for(int i=0;i<60;i++) gate.Tick(null,false,false,true,1d/60);
        bool pending = gate.Pending;
        var decision = digital ? Read(0,.015,digital:true,poll:false) : Read(0,.0114);
        if (!digital) decision = Read(1,.0114);
        if (decision != quiet) gate.Stop("Manual takeover");
        for(int i=0;i<90;i++) gate.Tick(null,false,false,true,1d/60);
        Check(pending && !gate.Pending && gate.Owner == null && gate.Phase == DrivePhase.Off &&
            gate.Arm(1,true), $"Takeover clears pending steering until explicit engagement, digital={digital}");
    }
}

static void CheckPilotTrace()
{
    // 4.1.1.97 reticle-mode defaults. Fixture inputs, never a hardware sample.
    static bool Yaw(float yaw) => SteeringGate.Pilot(0, yaw, 0, 0, .02);
    static float Mouse(int counts) => counts * .4f * .0015f;
    Check(!Yaw(.015f) && !Yaw(-.015f), "Digital yaw at full value falls below takeover");
    Check(!Yaw(Mouse(1)) && !Yaw(Mouse(33)) && Yaw(Mouse(34)), "Small analog yaw and first crossing at default sensitivity");
    Check(Enumerable.Repeat(Mouse(5),35).All(y => !Yaw(y)) && 35 * Mouse(5) > .02,
        "Sustained small turns do not accumulate in the current pilot gate");
    Check(!Yaw(0) && SteeringGate.Pilot(0,0,1,0,.02), "Neutral flight during camera movement differs from cockpit roll");

    var w = new PilotWindow();
    Check(!w.Observe(false) && !w.Take(), "No trace on idle polls");
    Check(w.Observe(true) && w.Take() && w.Observe(false) && w.Take() && w.Count == 2 && w.Tick == 0,
        "Short tap and release retained separately within one update");
    for (int i = 0; i < PilotWindow.Quiet; i++) w.EndTick();
    Check(!w.Open && w.Observe(true) && w.Attempt == 2 && w.Count == 0, "Neutral interval separates attempts");
    for (int i = 0; i < PilotWindow.MaxTicks; i++) { w.Observe(true); w.EndTick(); }
    Check(!w.Open && !w.Observe(true), "Continuous motion cannot immediately restart a capped capture");
    for (int i = 0; i < PilotWindow.Quiet; i++) w.EndTick();
    w.Observe(true);
    for (int i = 0; i < PilotWindow.MaxRows; i++) w.Take();
    Check(!w.Take() && w.EndTick() && w.Count == PilotWindow.MaxRows, "Callback burst capped");
    for (int i = 0; i < 12; i++)
    {
        for (int j = 0; j < PilotWindow.Quiet; j++) w.EndTick();
        w.Observe(true);
    }
    Check(w.Attempt == PilotWindow.Attempts && !w.Open, "Per-seat attempt budget enforced");
}

static void CheckSteering()
{
    const double r = RateController.Rad, dt = 1d/60;
    var f = new Vector3D(0,0,-1);
    var u = new Vector3D(0,1,0);
    var right = new Vector3D(1,0,0);
    Vector3D Heading(double radians) => new(Math.Sin(radians), 0, -Math.Cos(radians));
    var control = new RateController();
    Check(SteeringSafety.Working(false, true, 1) && !SteeringSafety.Working(true, true, 1) &&
        !SteeringSafety.Working(false, false, 1) && !SteeringSafety.Working(false, true, 0) &&
        !SteeringSafety.Working(false, true, double.NaN), "Power loss and invalid gyro capacity fail closed");
    var ore = Guid.NewGuid();
    Check(SteeringSafety.Acquired(true,ore,SignalState.Acquired,f) &&
        !SteeringSafety.Acquired(true,ore,SignalState.Lost,f) &&
        !SteeringSafety.Acquired(true,null,SignalState.Acquired,f) &&
        !SteeringSafety.Acquired(false,ore,SignalState.Acquired,f) &&
        !SteeringSafety.Acquired(true,ore,SignalState.Acquired,null),
        "Reject lost target, Tracking Off, removed designation and stale centre");
    Check(Enum.GetValues<DrivePhase>().All(phase => !SteeringSafety.Apply(true,phase,true) &&
        !SteeringSafety.Apply(false,phase,false) && SteeringSafety.Apply(false,phase,true)==(phase==DrivePhase.Active)),
        "Dry run never writes and powered operation requires active authority");
    RotationPlan? Plan(Vector3D? target, Vector3D v = default) =>
        control.Step(default, f, u, target, v, .6, dt);
    foreach (double degrees in new double[] {0,.5,5,45,90,180})
    {
        control.Reset();
        var p = Plan(Heading(degrees*r))!.Value;
        Check(Math.Abs(p.Error-degrees)<1e-8 && !p.Settled &&
            (degrees == 0 ? p.Desired.Length()==0 : p.Desired.Length()>0 &&
            p.Desired.Length() <= RateController.MaxAccel*dt+1e-10 &&
            (degrees == 180 ? p.Axis == u : p.Axis.Y < -.999)), $"Steering at {degrees} degrees");
    }
    foreach (var (mount,up,goal) in new[]{(f,u,right),(u,-f,right),(right,u,f)})
    {
        var p = control.Step(default,mount,up,goal,default,.5,dt)!.Value;
        Check(Vector3D.Dot(Vector3D.Cross(p.Axis,mount),goal) > .999 &&
            Math.Abs(Vector3D.Dot(p.Desired,mount)) < 1e-9, $"Shortest swing from {mount} without roll");
    }
    Check(Plan(null)==null && Plan(default(Vector3D))==null && Plan(new(double.NaN,0,0))==null &&
        Plan(f,new(double.PositiveInfinity,0,0))==null &&
        control.Step(default,f,u,right,default,0,dt)==null &&
        control.Step(default,f,u,right,default,1,0)==null, "Reject missing aim, invalid motion, timing and torque");
    Check(Plan(right,u)!.Value.Desired.Length() <= 10*r+1e-9 &&
        Plan(Heading(r),-u*.12)!.Value.Desired.Length() < .12, "Limit excessive momentum and brake near aim");
    Check(Plan(f,f*.03)!.Value.Desired == f*.03, "Preserve roll");
    Check(!SteeringSafety.Expired(250,100) && SteeringSafety.Expired(251,100) &&
        SteeringSafety.Expired(99,100), "Reject expired or out-of-order steering requests");
    foreach (int hz in new[] {30,60,120})
    {
        control.Reset();
        RotationPlan Offset(double degrees, double swing = 0) => control.Step(default,f,u,Heading(degrees*r),
            f*.03 - u*(swing*r),.6,1d/hz)!.Value;
        int delayTicks = (int)Math.Ceiling(.25 * hz);
        bool QuietFor(int count, double degrees, double swing = 0) =>
            Enumerable.Range(0,count).All(i => !Offset(degrees,swing).Settled);
        Check(QuietFor(hz,.1,.3) && QuietFor(hz,.25) && QuietFor(delayTicks-1,.1) &&
            !Offset(.26).Settled, $"Fast swing and threshold excursions reset qualification at {hz} Hz");
        Check(QuietFor(delayTicks-1,.2) && Offset(.2).Settled && control.CorrectionRate==0,
            $"Continuous quarter-second hold ignores roll at {hz} Hz");
        Check(Offset(.49).Settled && control.CorrectionRate==0 && !Offset(.50).Settled &&
            control.CorrectionRate>0, $"Hold to 0.49 and resume at 0.50 at {hz} Hz");
        Check(Enumerable.Range(0,hz).All(i => !Offset(i%2==0 ? .49 : .50).Settled &&
            control.CorrectionRate>0), $"Boundary sequence causes one restart at {hz} Hz");
        QuietFor(delayTicks-1,.10);
        control.MissedSample();
        Check(QuietFor(delayTicks-1,.10) && Offset(.10).Settled, $"Requalify after missed sample at {hz} Hz");
    }
    Check(Plan(null)==null && !Plan(Heading(.1*r))!.Value.Settled && control.CorrectionRate>0,
        "Target loss clears hold and stationary aim below 0.20 still corrects toward zero");
    var braking = Plan(Heading(.60*r), -u*(1.30*r) + f*.01)!.Value;
    Check(-braking.Desired.Y < 1.30*r && -braking.Desired.Y > 0 &&
        Math.Abs(Vector3D.Dot(braking.Desired,f)-.01)<1e-9,
        "Predictive braking reduces closing speed and preserves axial spin");
    TargetFeedback Display(double degrees, bool? held) =>
        TargetFeedback.Resolve(SignalState.Acquired,default,f,Heading(degrees*r),held);
    Check(Display(.1,false).Aim?.Band==AlignmentBand.Fine && Display(.49,true).Status=="Aligned" &&
        Display(.49,false).Status!="Aligned" && Display(.49,null).Status=="Aligned",
        "Powered indicator uses the controller latch and passive feedback remains geometric");

    // Torque-limited scalar plant. Uses actual velocity feedback and finite native response.
    foreach (var (torque,inertia,hz,initial) in new[]{(10d,20d,60,0d),(1d,50d,60,-.03),(1d,15d,30,.06)})
    {
        control.Reset();
        double angle=0, velocity=initial, peak=0, excess=0;
        int exits=0;
        bool reached=false;
        for(int i=0;i<60*hz;i++)
        {
            double a=torque/inertia, step=1d/hz;
            var p=control.Step(default,Heading(angle),u,right,-u*velocity,a,step)!.Value;
            if (!reached && p.Settled)
                Check(p.Error < .25 && Math.Abs(velocity) <= .25*r, $"Low-rate entry inside 0.25° at {hz} Hz");
            var command=-p.Desired.Y;
            if (Math.Abs(command-velocity)>Math.Min(a,RateController.MaxAccel)*step+1e-9)
                throw new InvalidOperationException("Acceleration limit");
            peak=Math.Max(peak,Math.Abs(command));
            velocity+=Math.Clamp((command-velocity)*.8,-a*step,a*step);
            angle+=velocity*step;
            excess=Math.Max(excess,angle-Math.PI/2);
            if (reached && !p.Settled) exits++;
            reached=p.Settled;
        }
        Check(peak<=10*r+1e-9 && peak>5*r && reached && exits==0 && excess<.5*r &&
            Math.Abs(velocity)<1e-7, $"Closed loop torque={torque} inertia={inertia} Hz={hz}, overshoot={excess/r:F3} deg");
        angle = Math.PI/2 - .51*r;
        int restarts = 0;
        for (int i=0; i<10*hz; i++)
        {
            var p = control.Step(default, Heading(angle), u, right, -u*velocity, torque/inertia, 1d/hz)!.Value;
            if (reached && !p.Settled) restarts++;
            reached = p.Settled;
            velocity += Math.Clamp((-p.Desired.Y-velocity)*.8, -torque/inertia/hz, torque/inertia/hz);
            angle += velocity/hz;
        }
        Check(restarts==1 && reached && Math.Abs(angle-Math.PI/2)<.25*r,
            $"Single restart and closed-loop reacquisition at {hz} Hz, final error={Math.Abs(angle-Math.PI/2)/r:F4} deg");
    }
    Check(!SteeringGate.Pilot(.01,0,0,0,.02) && SteeringGate.Pilot(-.03,0,0,0,.02) &&
        SteeringGate.Pilot(0,.1,0,0,.02) && SteeringGate.Pilot(0,0,.4,0,.02) &&
        SteeringGate.Pilot(0,0,0,.4,.02), "Pitch, yaw and both roll overrides ignore noise and exclude translation");
    var gate = new SteeringGate();
    Check(!gate.Arm(null,true) && !gate.Arm(1,false) && gate.Arm(1,true) &&
        !gate.Arm(2,true) && gate.Owner==1, "Require unambiguous eligible owner and refuse competing gyro");
    Check(!gate.Tick(null,true,false,true,dt) && gate.Phase==DrivePhase.Off && gate.Owner==null,
        "Manual rotation switches steering Off");
    Check(gate.Arm(1,true) && !gate.Tick(null,false,true,true,dt) &&
        gate.Phase==DrivePhase.Interface, "UI alone immediately suspends");
    for(int i=0;i<29;i++)
        if (gate.Tick(null,false,false,true,dt)) throw new InvalidOperationException("Early resume");
    Check(!gate.Tick(null,false,false,false,dt) && gate.Tick(null,false,false,true,dt),
        "UI pause requires neutral and fresh validation");
    foreach(string reason in new[]{"Target lost","Power lost","Seat exit","World unload","Access lost","Control error"})
    {
        Check(!gate.Tick(reason,false,false,true,dt) && gate.Owner==null && gate.Reason==reason &&
            !gate.Tick(null,false,false,true,dt) && gate.Arm(2,true) && gate.Phase==DrivePhase.Waiting,
            $"Clear control and require fresh engagement after {reason}");
    }
    gate.Stop("Session ended");
    gate.Stop("Session ended");
    Check(gate.Owner==null && gate.Phase==DrivePhase.Off, "Idempotent session cleanup");
}

static void CheckTraceWindow()
{
    var trace = new TraceWindow<int>();
    for (int i = 1; i <= 500; i++) trace.Push(i, 0.5);
    Check(trace.Entry == null && trace.Rows().Count() == TraceWindow<int>.Before &&
        trace.Rows().First().Index == 321, "Retain 180 pre-entry updates");
    trace.Push(501,.24,settled:false);
    trace.Push(502,null);
    trace.Push(503,.50,settled:false);
    trace.Push(504,.12,settled:true);
    trace.Push(505,.49,settled:true);
    trace.Push(506,.50,settled:false);
    Check(trace.Entry==501 && trace.SettledAt==504 && trace.Rebound==506 && !trace.Done,
        "Trace distinguishes entry, hold and first correction after settling");
    for (int i=507;i<=800;i++) trace.Push(i,.49);
    Check(trace.Done && trace.Tick==686 && trace.Rows().All(pair => pair.Index==pair.Row)
        && trace.Rows().First().Index==321, "Retain ordered pre-entry and correction tail");
    var timeout = new TraceWindow<int>();
    for (int i=0;i<1400;i++) timeout.Push(i,.20,settled:true);
    Check(timeout.Done && timeout.Tick==1201 && timeout.Rebound==null,"Stable hold trace is bounded");
    var longest = new TraceWindow<int>();
    for (int i=1;i<=2000;i++)
    {
        bool held = i>=501 && i<1701;
        longest.Push(i,held ? .2 : 2,settled:held);
    }
    Check(longest.Rows().Count()==1561 && longest.Rows().First().Index==321 &&
        longest.Rows().Last().Index==1881 && longest.Rebound==1701,
        "Last possible renewal retains the full correction tail");
    var early = new TraceWindow<int>();
    early.Push(1, 5);
    early.Push(2, null, true);
    early.Push(3, .1);
    Check(early.Done && early.Rows().Last().Row == 2 && early.Entry == null,
        "Disengagement seals pre-entry diagnostics without accepting stale updates");
}

static void CheckAccess()
{
    var ok = new AccessFacts
    {
        ClientAttached = true, ServerAttached = true, SessionMapped = true, ServerUpdate = true,
        SceneThread = true, SinglePlayerIds = true, PlayerComponent = true, Controller = true,
        IdentityValid = true, IdentityService = true, Registered = true, LocalMatch = true,
        ClientBound = true, ClientRoundTrip = true, EntityInScene = true, ExpectedComponent = true,
        CubeBlock = true, Grid = true, BlockPermissions = true, GridOwnership = true,
        OwnerValid = true, PermissionService = true, UseConfiguration = true, Relationship = "owner",
        SameGrid = true, Vanilla = true, GridOwner = true, BlockOwner = true
    };
    int calls = 0;
    bool Grant() { calls++; return true; }
    var missing = ok with { BlockPermissions = false };
    Check(missing.Evaluate(Grant) == new AccessResult("Access granted", "IsOwner grid and block")
        && missing.AdvancedUse == null && missing.Describe().Contains("BlockPermissionsComponent=False"),
        "Vanilla owner passes without invoking an inapplicable AdvancedUse");
    Check((missing with { Vanilla = false }).Evaluate(Grant).Status == "Permission information unavailable",
        "Unknown composition never inherits vanilla permissions");
    Check((missing with { BlockOwner = null }).Evaluate(Grant).Status == "Permission information unavailable",
        "Missing ownership evidence stays distinct from denial");
    Check(!(missing with { GridOwner = false, Relationship = "friendly" }).Evaluate(Grant).Granted &&
        !(missing with { BlockOwner = false }).Evaluate(Grant).Granted, "Both native ownership checks required");
    Check(!(missing with { IdentityValid = false }).Evaluate(Grant).Granted &&
        !(missing with { Registered = false }).Evaluate(Grant).Granted, "No owner path for unresolved identity");
    Check(!(missing with { EntityInScene = false }).Evaluate(Grant).Granted &&
        !(missing with { ExpectedComponent = false }).Evaluate(Grant).Granted, "No removed or wrong-type owner access");
    Check(!(missing with { SameGrid = false }).Evaluate(Grant).Granted &&
        !(ok with { SameGrid = false }).Evaluate(Grant).Granted, "Unrelated grid blocked on both paths");
    Check(!(missing with { GridOwnership = false }).Evaluate(Grant).Granted &&
        !(missing with { ServerUpdate = false }).Evaluate(Grant).Granted, "Require ownership and server authority");
    Check((missing with { BlockPermissions = true }).Evaluate(() => false).Status == "Access denied",
        "Explicit denial cannot fall back to owner policy");
    int opened = 0, closed = 0;
    using var leases = new Subscriptions<string, TestLease>();
    void Poll(AccessFacts sample) => leases.ReconcileOwners(sample.Evaluate(Grant).Granted ?
        [(1L, "detector")] : [], _ => { opened++; return new TestLease(() => closed++); });
    Poll(missing);
    var transferred = missing with { GridOwner = false, BlockOwner = false };
    Poll(transferred);
    Poll(transferred);
    Check(opened == 1 && closed == 1 && !leases.Active.Any(), "Ownership transfer releases once");
    Poll(missing);
    leases.Clear();
    Check(opened == 2 && closed == 2, "Restored ownership creates a fresh lease");
    Check((ok with { EntityInScene = false }).Evaluate(Grant).Status == "Entity unavailable", "Removed gyro");
    Check((ok with { SessionMapped = false }).Evaluate(Grant).Status == "Identity unavailable", "Stale session");
    Check((ok with { PlayerComponent = false }).Evaluate(Grant).Status == "Identity unavailable", "Missing client player");
    Check((ok with { ClientBound = false }).Evaluate(Grant).Status == "Identity unavailable", "Missing client binding");
    Check((ok with { ClientRoundTrip = false }).Evaluate(Grant).Status == "Identity unavailable", "Mismatched mapping");
    Check((ok with { LocalMatch = false }).Evaluate(Grant).Status == "Identity unavailable", "Server identity mismatch");
    Check(!(ok with { ServerUpdate = false }).Evaluate(Grant).Granted &&
        !(ok with { SinglePlayerIds = false }).Evaluate(Grant).Granted, "Require server and single-player mapping");
    Check(!(ok with { GridOwnership = false }).Evaluate(Grant).Granted &&
        !(ok with { OwnerValid = false }).Evaluate(Grant).Granted, "No inferred owner");
    Check(!(ok with { PermissionService = false }).Evaluate(Grant).Granted &&
        !(ok with { UseConfiguration = false }).Evaluate(Grant).Granted, "No permission defaults");
    Check((ok with { Error = "controller" }).Evaluate(Grant).Status == "API evaluation failure" && calls == 0,
        "Unavailable data fails closed before native invocation");
    var failed = ok.Evaluate(() => throw new InvalidOperationException("sensitive value"));
    Check(failed.Status == "API evaluation failure" && !failed.Reason.Contains("sensitive value") &&
        ok.AdvancedUse == null, "Native exception kept distinct from denial without logging payload");
    Check(ok.Evaluate(() => false).Status == "Access denied" && ok.AdvancedUse == false, "Explicit native denial");
    Check(ok.Evaluate(Grant).Granted && ok.AdvancedUse == true && calls == 1, "Permissioned block requires positive native evaluation");
}

static void CheckSessionCleanup()
{
    int acquired = 0, released = 0;
    TestLease Acquire(int key) { acquired++; return new(() => released++); }
    using var first = new Subscriptions<int, TestLease>();
    first.ReconcileOwners([(1, 10), (2, 10), (1, 20)], Acquire);
    first.DropOwner(1);
    first.DropOwner(1);
    Check(first.Active.Count() == 1 && released == 1, "Removed gyro releases only unshared detectors");
    first.DropOwner(2);
    Check(!first.Active.Any() && released == 2, "Off on final gyro releases shared detector");
    first.ReconcileOwners([(2, 10)], Acquire);
    first.Remove(10);
    first.DropOwner(2);
    first.Dispose();
    first.ReconcileOwners([(2, 10)], Acquire);
    Check(acquired == 3 && released == 3, "Detector removal before gyro and unload, no reactivation");

    // Reuse the same numeric IDs in new worlds. Old callbacks must remain scoped
    // to the closed table even if fired after the new world has attached.
    Action? delayed = null;
    for (int i = 0; i < 32; i++)
    {
        using var world = new Subscriptions<int, TestLease>();
        world.ReconcileOwners([(1, 10), (1, 10), (2, 20)], Acquire);
        delayed?.Invoke();
        if (world.Active.Count() != 2) throw new Exception("Stale world callback");
        if (i % 2 == 0) world.Remove(10);
        else world.DropOwner(2);
        world.Dispose();
        delayed = () => { world.Remove(10); world.DropOwner(2); world.Dispose(); };
    }
    delayed?.Invoke();
    Check(acquired == 67 && acquired == released, "Repeated world transitions balance all subscriptions");

    using var closing = new Subscriptions<int, TestLease>();
    closing.ReconcileOwners([(1, 10), (1, 20)], key =>
    {
        closing.Dispose();
        return Acquire(key);
    });
    Check(!closing.Active.Any() && acquired == released, "Shutdown during acquisition releases returning lease");
    using var fault = new Subscriptions<int, TestLease>();
    int attempts = 0;
    fault.ReconcileOwners([(1, 10), (1, 20)], key => new TestLease(() =>
    {
        attempts++;
        if (key == 10) throw new InvalidOperationException("simulated cleanup fault");
    }));
    try { fault.Dispose(); }
    catch (AggregateException e) when (e.InnerExceptions.Count == 1) { }
    fault.Dispose();
    Check(attempts == 2 && !fault.Active.Any(), "Release continues after one cleanup fault without duplicate disposal");
}

static void CheckDetection()
{
    Guid iron = OreCatalog.Materials[0], nickel = OreCatalog.Materials[1];
    static Vector3D X(double x) => new(x, 0, 0);
    var origin = new Vector3D(10000000, 25, -12);
    var detector = new OreProvider<int>(iron);
    var box = new Deposit<int>(1, iron, origin + new Vector3D(2, 3, -1), origin + new Vector3D(4, 5, 1));
    detector.Observe(box, origin, 4);
    detector.Observe(box, origin + X(1), 20);
    detector.Observe(box with { Id = 2, Material = nickel }, origin, 20);
    var resolver = new TargetResolver<int>();
    var result = resolver.Resolve(origin, detector);
    Check(result.Matches == 1, "Merge native IDs across detectors and reject other ore");
    Check(result.Target?.Position == origin + new Vector3D(3, 4, 0) && result.Target.Metres == 5,
        "World bounds centre and distance from mounted gyro");
    Check((result.Target!.Direction - new Vector3D(0.6, 0.8, 0)).Length() < 1e-8, "Unit direction");
    var edge = new OreProvider<int>(iron);
    edge.Observe(box, origin, 4);
    Check(edge.Candidates().Count() == 1, "Range intersects bounds despite centre beyond range");
    edge.Observe(new(2, iron, X(100), X(102)), X(0), 100);
    edge.Observe(new(3, iron, X(3), X(1)), X(0), 100);
    Check(edge.Candidates().Count() == 1, "Strict native range limit and invalid bounds");
    OreProvider<int> Frame(params (int Id, double Metres)[] points)
    {
        var p = new OreProvider<int>(iron);
        foreach (var (id, x) in points) p.Observe(new(id, iron, X(x), X(x)), X(0), 1000);
        return p;
    }
    var track = new TargetResolver<int>();
    Check(track.Resolve(X(0), Frame((2, 105), (1, 100))).Target?.Id == 1, "Nearest first");
    Check(track.Resolve(X(0), Frame((1, 100), (2, 96))).Target?.Id == 1, "Keep lock within five percent");
    Check(track.Resolve(X(0), Frame((1, 100), (2, 94))).Target?.Id == 2, "Switch beyond relative margin");
    Check(track.Resolve(X(0), Frame((2, 10), (1, 9))).Target?.Id == 2, "Keep lock inside absolute margin");
    Check(track.Resolve(X(0), Frame((1, 80))).Target?.Id == 1, "Replace lost lock without hysteresis");
    Check(track.Resolve(X(0), Frame()).Lost && !track.Resolve(X(0), Frame()).Lost, "Report loss on transition");
    Check(track.Resolve(X(0), Frame((1, 0))).Target == null, "No undefined direction at centre");
    var immediate = new TargetResolver<int>(0, 0);
    immediate.Resolve(X(0), Frame((1, 10)));
    Check(immediate.Resolve(X(0), Frame((1, 10), (2, 9))).Target?.Id == 2, "Configurable switch thresholds");

    var a = new DetectionFeed<int, Deposit<int>>();
    var b = new DetectionFeed<int, Deposit<int>>();
    a.Known.Add(1, box);
    b.Added(1, box);
    b.Drain();
    for (int i = 0; i < 100; ++i) a.Drain();
    Check(a.Known[1] == box, "Stationary late snapshot survives silent updates");
    a.Removed(1);
    a.Drain();
    Check(a.Known.Count == 0 && b.Known.ContainsKey(1), "Second detector retains shared observation");
    b.Removed(1);
    b.Added(1, box);
    b.Removed(1);
    b.Drain();
    Check(b.Known.Count == 0, "Ordered re-entry and last report removed");

    var registry = new Designations<object>();
    var gyro = new object();
    long id = registry.Observe(gyro).Id;
    registry.Set(gyro, id, true);
    Check(!registry.Requested.Any(), "Designation alone does not request scanning");
    registry.Select(gyro, id, TargetChoice.Highlight(0));
    long revision = registry.Revision;
    registry.Select(gyro, id, TargetChoice.Highlight(1));
    Check(registry.Revision != revision && registry.Requested.Single().Value.Target == nickel,
        "Changed ore wakes detector reconciliation");
    registry.Select(gyro, id, TargetChoice.Off);
    Check(!registry.Requested.Any(), "Tracking Off drops the request");
    registry.Select(gyro, id, TargetChoice.Highlight(0));
    registry.Remove(gyro);
    Check(!registry.Requested.Any(), "Gyro removal drops the request");

    int subscribed = 0, released = 0;
    TestLease Open(int key) { subscribed++; return new TestLease(() => released++); }
    using var leases = new Subscriptions<int, TestLease>();
    leases.Reconcile([1, 1, 2], Open);
    leases.Reconcile([2, 1], Open);
    Check(subscribed == 2 && released == 0, "One subscription per detector across requests");
    leases.Reconcile([2], Open);
    leases.Reconcile([1, 2], Open);
    Check(subscribed == 3 && released == 1, "Power loss and restoration");
    leases.Remove(2);
    leases.Remove(2);
    Check(released == 2, "Detector removal releases once");
    leases.Reconcile([], Open);
    Check(released == subscribed, "Last request off releases all");
    leases.Reconcile([3, 4], Open);
    leases.Dispose();
    leases.Dispose();
    Check(released == subscribed, "Unload cleanup is idempotent");
}

static void CheckLayout()
{
    var hd = WheelLayout.Place(0, 0, 1920, 1080, 960, 540);
    Check(hd == (0.88, 0, 0), "Native 832 wheel reduced by 12 percent");
    var wide = WheelLayout.Place(-320, 0, 2240, 1080, 920, 535);
    Check(wide == (0.88, 40, 5), "Centre inside offset ultrawide viewport");
    foreach (var (width, height) in new[] { (1280, 720), (960, 540), (720, 1280), (3840, 2160) })
    {
        var fit = WheelLayout.Place(0, 0, width, height, 416, 416);
        Check(fit.Scale > 0 && fit.Scale * WheelLayout.Diameter <= Math.Min(width, height) - 23.99 &&
            fit.X + 416 == width / 2 && fit.Y + 416 == height / 2, $"Viewport fit {width}x{height}");
    }
    Check(Math.Pow(WheelLayout.CentreWidth, 2) + Math.Pow(WheelLayout.CentreHeight, 2) < 400 * 400,
        "Centre panel corners fit inside opaque disc");
}

static void CheckFocus()
{
    static WheelScreen Hud(string name) => new(name, false, true, false);
    WheelScreen[] common = [Hud("HUDNotificationsScreen"), Hud("NotificationsScreen"), Hud("AlphaBannerOverlayScreen")];
    WheelScreen[] cockpit = [.. common, Hud("MissionScreen"), Hud("FanfareScreen"), Hud("CockpitHUDScreen"),
        Hud("ToolbarScreen"), Hud("CockpitGyroScreen")];
    var owner = new WheelScreen("TerminalScreen", true, true, false, OwnTerminal: true, Focused: true);
    WheelScreen[] inspector = [.. common, owner];
    static string? Reject(WheelScreen[] screens, bool terminal = false, bool active = true,
        bool typing = false, bool chat = false, bool cursor = false) =>
        WheelScreen.Reject(true, active, typing, chat, terminal, cursor, screens);

    Check(Reject(inspector, terminal: true, cursor: true) == null, "003a designated terminal trace");
    Check(Reject(cockpit) == null, "003a piloting trace");
    Check(Reject(common, true) != null, "Inspector closed during lookup");
    Check(Reject([.. common, owner with { OwnTerminal = false }], true) != null, "Unrelated terminal");
    Check(Reject(inspector) != null, "Cockpit shortcut cannot use terminal ownership");
    foreach (var name in new[] { "PauseScreen", "SettingsScreen", "InventoryScreen", "OtherModal" })
    {
        var modal = new WheelScreen(name, true, false, false);
        Check(Reject([.. cockpit, modal]) != null && Reject([.. inspector, modal], true) != null, name);
    }
    Check(Reject([.. cockpit, Hud("UnknownScreen")]) != null, "Unknown lower-input blocker");
    Check(Reject([.. cockpit, Hud("ToolbarScreen") with { General = true }]) != null, "Interactive HUD");
    Check(Reject([.. cockpit, Hud("MissionScreen") with { AllowsLower = false }]) != null, "Exclusive HUD");
    Check(Reject([.. cockpit, Hud("NotificationsScreen") with { Focused = true }]) != null, "Focused overlay");
    Check(Reject(cockpit, active: false) != null && Reject(inspector, true, active: false) != null, "Inactive game");
    Check(Reject(cockpit, chat: true) != null && Reject(inspector, true, chat: true) != null, "Chat focus");
    Check(Reject([.. cockpit, new("ChatScreen", false, true, true)]) != null, "Open chat screen");
    Check(Reject(cockpit, typing: true) != null && Reject(inspector, true, typing: true) != null, "Typing");
    Check(Reject(cockpit, cursor: true) != null, "Cockpit cursor owned by UI");
}
CheckDesignations();

[MethodImpl(MethodImplOptions.NoInlining)]
static void CheckDesignations()
{
    var state = new Designations<object>();
    var a = new object();
    var b = new object();
    var first = state.Observe(a);
    var second = state.Observe(b);
    Check(first.Id != second.Id && !first.Designated && !second.Designated, "Distinct, initially vanilla");
    Check(state.Set(a, first.Id, true) && first.Designated && !second.Designated, "Designate A alone");
    Check(state.Set(b, second.Id, true) && state.Set(a, first.Id, false) &&
        !first.Designated && second.Designated, "Remove A designation independently");
    state.Remove(b);
    Check(state.Find(b) == null && !state.Set(b, second.Id, true), "Reject removed block");
    var replacement = state.Observe(b);
    Check(!state.Set(b, second.Id, true) && !replacement.Designated, "Reject stale identity after reuse");
    Check(new Designations<object>().Find(a) == null, "New session starts empty");
}
CheckSelector(Path.GetFullPath(Path.Combine(game, "..", "GameData", "Vanilla", "Content")));

static void CheckSelector(string content)
{
    static JsonElement Definition(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path), new() { AllowTrailingCommas = true });
        return doc.RootElement.GetProperty("$Value").Clone();
    }
    IEnumerable<JsonElement> Read(string folder) =>
        Directory.EnumerateFiles(Path.Combine(content, folder), "*.def", SearchOption.AllDirectories)
            .Select(Definition);

    // Installed composition deltas are evidence about the template, not runtime authorization.
    string Composition(string stem) => File.ReadAllText(Path.Combine(content, stem + "_ServerComposition.def"));
    const string blockPermission = "BlockPermissionsComponent";
    Check(Composition("Templates/Blocks/Breakable/Cockpit").Contains(blockPermission),
        "Control sample declares block permissions");
    Check(new[] { "Templates/BasePrefab", "Templates/BasePowerableBlockBreakable",
        "Templates/Blocks/Breakable/Gyroscopes", "Templates/Blocks/Breakable/OreDetector",
        "Blocks/Gyroscopes/Gyroscopes/50/Gyroscope50", "Blocks/Gyroscopes/Gyroscopes/250/Gyroscope250",
        "Blocks/Gyroscopes/Gyroscopes/750/Gyroscope750", "Blocks/RSS_Scanner/100/OreDetector100",
        "Blocks/RSS_Scanner/500/OreDetector500" }.All(stem => !Composition(stem).Contains(blockPermission)),
        "Retail gyro and detector compositions omit block permissions");
    foreach (var stem in new[] { "Blocks/Gyroscopes/Gyroscopes/50/Gyroscope50",
        "Blocks/Gyroscopes/Gyroscopes/250/Gyroscope250", "Blocks/Gyroscopes/Gyroscopes/750/Gyroscope750",
        "Blocks/RSS_Scanner/100/OreDetector100", "Blocks/RSS_Scanner/500/OreDetector500" })
    {
        var gyro = stem.Contains("Gyroscope");
        var id = Definition(Path.Combine(content, stem + "_ServerComposition.def")).GetProperty("Guid").GetGuid();
        var prefab = Definition(Path.Combine(content, stem + "_Server.def")).GetProperty("_entity").GetProperty("Definition").GetGuid();
        Check(id == prefab && AccessFacts.KnownVanilla(id, gyro) && !AccessFacts.KnownVanilla(id, !gyro),
            $"Server composition matches only its own operation: {Path.GetFileName(stem)}");
    }
    var supported = Definition(Path.Combine(content, "Templates/Blocks/BaseDefinitions/OreDetectorComponentDefinition.def"))
        .GetProperty("DetectableOreMaterials").EnumerateArray().Select(v => v.GetProperty("Value").GetGuid()).ToHashSet();
    Check(supported.Count == 14 && supported.SetEquals(OreCatalog.Materials), "All native detector material IDs");
    var mappings = Read("Environment/System/VoxelMaterialGameDefinitions")
        .Where(v => v.TryGetProperty("VoxelMaterialDefinition", out var m) && m.ValueKind == JsonValueKind.Array).ToList();
    var items = Read("Items/Ores").Where(v => v.TryGetProperty("DisplayName", out _) &&
        v.TryGetProperty("Icon", out _)).ToDictionary(v => v.GetProperty("Guid").GetGuid());
    var blocks = new Designations<object>();
    var a = new object();
    var b = new object();
    var one = blocks.Observe(a);
    var two = blocks.Observe(b);
    Check(!blocks.Select(a, one.Id, TargetChoice.Highlight(0)), "Reject undesignated gyro");
    Check(new WheelGesture(true, 0) { Hover = 2 }.Finish() == null, "No eligible recipient");
    Check(new WheelGesture(true, 2) { Hover = 2 }.Finish() == null, "No implicit selection between two gyros");
    var multi = new WheelGesture(true, 2) { Hover = 4 };
    multi.NextRecipient();
    multi.NextRecipient();
    Check(multi.Recipient == 1 && multi.Finish()?.Material == OreCatalog.Materials[4], "Explicit second gyro");
    blocks.Set(a, one.Id, true);
    blocks.Set(b, two.Id, true);
    string[] names = ["Iron", "Nickel", "Cobalt", "Copper", "Gold", "Silver", "Platinum",
        "Uranium", "Titanium", "Chromium", "Lead", "Magnesium", "Silicon", "Ice"];
    for (int i = 0; i < names.Length; i++)
    {
        var id = OreCatalog.Materials[i];
        var map = mappings.Single(m => m.GetProperty("VoxelMaterialDefinition").EnumerateArray()
            .Any(k => k.GetProperty("Value").GetGuid() == id));
        var item = items[map.GetProperty("YieldType").GetGuid()];
        var label = item.GetProperty("DisplayName").GetString();
        var icon = item.GetProperty("Icon").GetString();
        bool valid = label == "Ore" + names[i] && icon?.StartsWith("{G}") == true && Guid.TryParse(icon[3..], out _);
        foreach (bool hold in new[] { true, false })
        {
            var gesture = new WheelGesture(hold) { Hover = i };
            valid &= blocks.Select(a, one.Id, gesture.Finish()) && one.Target == id;
        }
        Check(valid, $"{label} material, icon, hold and click selection");
    }
    var cancel = new WheelGesture(true) { Hover = 1 };
    Check(!blocks.Select(a, one.Id, cancel.Finish(cancel: true)) && cancel.Finish() == null &&
        one.Target == OreCatalog.Materials[13], "Escape followed by key release preserves Ice");
    Check(!blocks.Select(a, one.Id, new WheelGesture(true).Finish()) &&
        one.Target == OreCatalog.Materials[13], "Release without hover preserves Ice");
    Check(blocks.Select(b, two.Id, TargetChoice.Highlight(0)) && two.Target != one.Target, "Independent ores");
    Check(blocks.Select(a, one.Id, new WheelGesture(false).Finish(off: true)) && one.Target == null &&
        one.Designated && two.Target == OreCatalog.Materials[0], "Explicit Off clears only A");
    blocks.Remove(b);
    var next = blocks.Observe(b);
    blocks.Set(b, next.Id, true);
    Check(next.Target == null && !blocks.Select(b, two.Id, TargetChoice.Highlight(3)), "Replacement rejects old selection");
    blocks.Select(b, next.Id, TargetChoice.Highlight(2));
    blocks.Set(b, next.Id, false);
    Check(next.Target == null, "Undesignation clears selection");
}

[MethodImpl(MethodImplOptions.NoInlining)]
static void CheckPoses()
{
    var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
    var grid = new WorldTransform(new Vector3D(10000000, 25, 0), quarter);
    var straight = MountedPose.From(new RelativeTransform(Vector3.Zero, Quaternion.Identity), grid);
    var sideways = MountedPose.From(new RelativeTransform(Vector3.UnitX, quarter), grid);
    Check((straight.Forward + Vector3.UnitX).Length() < 1e-5 &&
        (sideways.Forward - Vector3.UnitZ).Length() < 1e-5, "Independent world axes on rotated grid");
    Check((sideways.Position - new Vector3D(10000000, 25, -1)).Length() < 1e-5,
        "World position includes rotated mounting offset");
    var tilted = MountedPose.From(new RelativeTransform(Vector3.Zero,
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2)), grid);
    Check((tilted.Forward - Vector3.UnitY).Length() < 1e-5, "Noncommuting rotations use block then grid");
}

static void CheckOrientationTrace()
{
    var grid = new WorldTransform(new Vector3D(130400,-11030,-139520),
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, .82f));
    var seat = new RelativeTransform(new Vector3(1,2,3),
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, .63f));
    var basis = CockpitBasis.From(seat, grid);
    var same = (Vector3D)MountedPose.From(seat, grid).Forward;
    Check(basis.Describe(same) == "Forward" && basis.Describe(-same) == "Backward",
        "Rotated seat and gyro share a grid transform");
    var standard = CockpitBasis.From(new RelativeTransform(Vector3.Zero, Quaternion.Identity),
        new WorldTransform(Vector3D.Zero, Quaternion.Identity));
    foreach (var (axis, label) in new (Vector3D, string)[]
        { (new(0,0,-1),"Forward"), (new(0,0,1),"Backward"), (new(0,1,0),"Up"),
          (new(0,-1,0),"Down"), (new(-1,0,0),"Left"), (new(1,0,0),"Right") })
        Check(standard.Describe(axis) == label, $"Cockpit axis {label}");
    Check(basis.Describe(basis.Up) == "Up" && basis.Describe(-basis.Right) == "Left" &&
        basis.Describe(basis.Right + same) == "Oblique" && basis.Describe(default) == "Unavailable",
        "Rotated cockpit accepts angled and missing directions without guessing");
    var trace = new OrientationTrace();
    var state = new OrientationState(1, default, OreCatalog.Materials[0], "Right", false,
        SignalState.Acquired, AlignmentBand.Fine, 1920, 1080);
    Check(trace.Changed(state,0) && !trace.Changed(state,60000), "Steady orientation logs once");
    var edge = state with { Edge=true };
    Check(trace.Changed(edge,61000) && !trace.Changed(state,61001) && trace.Changed(state,61500),
        "Changing clamp state logs with a debounce interval");
    Check(trace.Changed(state with { Gyro=2 },62000) && trace.Changed(state with { Width=1280 },63000),
        "Rebinding a gyro or resizing triggers diagnostics");
}

static void CheckFeedback()
{
    var origin = new Vector3D(130415.3, -11033.43, -139522.41);
    var forward = new Vector3D(0,0,-1);
    var point = origin + forward*96.5;
    var straight = Alignment.Measure(origin, forward*3, point);
    Check(straight is { Degrees: 0, Band: AlignmentBand.Aligned, Metres: 96.5 }, "Aligned non-unit axis");
    Check(Alignment.Measure(origin, new(1,0,0), point) is { Degrees: 90 }, "Right angle");
    Check(Alignment.Measure(origin, -forward, point) is { Degrees: 180 }, "Opposite axis");
    var mount = MountedPose.From(new RelativeTransform(new Vector3(1,2,-3),
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.71f)),
        new WorldTransform(origin, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -1.31f)));
    var axis = (Vector3D)mount.Forward;
    var angled = Alignment.Measure(mount.Position, axis, mount.Position + axis*88);
    Check(angled is { Degrees: < 1e-8 } && Math.Abs(angled.Value.Direction.Length()-1) < 1e-12,
        "Arbitrary mount and grid rotations determine aim");
    Check(Alignment.Measure(new(), forward, new Vector3D(1e-12,0,-1)) is { Degrees: > 0 and < 1e-8 },
        "Near-parallel angle retains precision");
    Check(Alignment.Measure(origin, default, point) == null && Alignment.Measure(origin, forward, origin) == null &&
        Alignment.Measure(origin, forward, null) == null, "Zero and missing target rejected");
    Check(Alignment.Measure(origin, new(double.NaN,0,0), point) == null &&
        Alignment.Measure(origin, forward, new Vector3D(double.PositiveInfinity,0,0)) == null,
        "Nonfinite data rejected");
    foreach (var (degrees, band) in new[] { (10.0001,AlignmentBand.Misaligned), (10,AlignmentBand.Approaching),
        (2.0001,AlignmentBand.Approaching), (2,AlignmentBand.Fine), (.5,AlignmentBand.Fine),
        (.49999,AlignmentBand.Aligned) })
        Check(AlignmentLimits.Default.Classify(degrees) == band, $"Alignment boundary {degrees}");
    Check(new AlignmentLimits(15,4,1).Classify(.7) == AlignmentBand.Aligned, "Configurable tolerance");
    var acquired = TargetFeedback.Resolve(SignalState.Acquired, origin, forward, point);
    Check(acquired.Status == "Aligned" && acquired.Centre == point && acquired.Values.Contains("°"),
        "Acquired feedback carries current alignment and distance");
    foreach (var state in Enum.GetValues<SignalState>())
    {
        if (state == SignalState.Acquired) continue;
        var unavailable = TargetFeedback.Resolve(state, origin, forward, point);
        Check(unavailable.Centre == null && unavailable.Aim == null && unavailable.Values == "",
            $"Clear target and numbers on {state}");
    }
    Check(TargetFeedback.Resolve(SignalState.Acquired, origin, forward, null).State == SignalState.Lost,
        "Missing acquisition never leaves old measurements");
}

static void CheckProjection()
{
    var m = new MatrixD { M11 = 0.75, M22 = 1.2, M34 = -1, M41 = -3, M42 = 1.2 };
    var p = new Vector3D(6,1,-10);
    var native = Vector3D.Transform(p,m);
    var marker = HudProjection.Project(m,p,false,1920,1080);
    Check(marker is { Edge:false } && Math.Abs(marker.Value.X-(1+native.X)*960)<1e-8 &&
        Math.Abs(marker.Value.Y-(1-native.Y)*540)<1e-8, "View projection matches native homogeneous transform");
    Check(HudProjection.Project(m,new(0,0,-1),true,1920,1080) is { X:960,Y:540,Edge:false },
        "Direction ignores camera translation");
    Check(HudProjection.Project(m,p,false,960,540) is { } scaled &&
        Math.Abs(2*scaled.X-marker!.Value.X)<1e-8, "Logical viewport scaling");
    Check(HudProjection.Project(m,new(100,0,-1),true,1920,1080) is { Edge:true, X:> 1800 and < 1920 },
        "Off-screen axis clamped inside viewport");
    Check(HudProjection.Project(m,new(7,1,12),false,1280,720) is { Edge:true, Dx:> 0, Dy:< 0 },
        "Rear deposit preserves right and up without mirroring");
    Check(HudProjection.Project(m,new(0,0,1),true,800,600) is { Edge:true, X:400, Dy:1 },
        "Exactly behind gives deterministic bottom cue");
    Check(HudProjection.Project(m,new(-1,0,0),true,1280,720) is { Edge:true,Dx:< 0 },
        "Camera plane does not divide by zero");
    Check(HudProjection.Project(m,default,true,1280,720) == null &&
        HudProjection.Project(m,p,false,0,0) == null &&
        HudProjection.Project(m,new(double.NaN,0,0),true,1280,720) == null, "Reject invalid projection");
}

static void CheckHudLifecycle()
{
    Check(HudVisibility.Current(true,true,5) && !HudVisibility.Current(false,true,5) &&
        !HudVisibility.Current(true,false,5) && !HudVisibility.Current(true,true,501),
        "Hide feedback on seat exit, unload and stale delivery");
    Check(HudVisibility.Eligible(true,true,true,true) && !HudVisibility.Eligible(false,true,true,true) &&
        !HudVisibility.Eligible(true,false,true,true) && !HudVisibility.Eligible(true,true,false,true) &&
        !HudVisibility.Eligible(true,true,true,false), "HUD requires exact grid, designation, target request and toggle");
    var blocks = new Designations<object>();
    var gyro = new object();
    var entry = blocks.Observe(gyro);
    blocks.Set(gyro,entry.Id,true);
    blocks.Select(gyro,entry.Id,TargetChoice.Highlight(1));
    entry.Report(SignalState.Acquired, new Vector3D(20,2,3));
    Check(blocks.SetHud(gyro,entry.Id,false) && !entry.ShowHud && entry.Centre.HasValue &&
        blocks.Requested.Count() == 1 && entry.Target == OreCatalog.Materials[1], "Hide HUD without stopping detection");
    blocks.Select(gyro,entry.Id,TargetChoice.Highlight(3));
    Check(entry.Centre == null && entry.Signal == SignalState.Searching, "Changing ore clears previous target");
    entry.Report(SignalState.Acquired, new Vector3D(1,2,3));
    blocks.Select(gyro,entry.Id,TargetChoice.Off);
    Check(!entry.ShowHud && entry.Centre == null && !blocks.Requested.Any(), "Off clears feedback independently");
    blocks.Remove(gyro);
    var replacement = blocks.Observe(gyro);
    Check(replacement.ShowHud && replacement.Centre == null && !blocks.SetHud(gyro,entry.Id,false),
        "Replacement rejects stale HUD toggle and starts empty");
}

static void CheckGridCoordination()
{
    var state = new Designations<object>();
    object a = new(), b = new(), vanilla = new();
    var first = state.Observe(a);
    var second = state.Observe(b);
    var stock = state.Observe(vanilla);
    var gate = new SteeringGate();
    GridCoordinator Grid() => GridCoordinator.For(gate.Owner, true, true);
    IEnumerable<long> Ids() => state.Designated.Select(x => x.Value.Id);
    long? Choose(long? id = null) => Grid().Choose(Ids(), id, out _);

    Check(Choose() == null && Choose(stock.Id) == null, "Conventional gyro cannot steer");
    state.Set(a, first.Id, true);
    state.Select(a, first.Id, TargetChoice.Highlight(3));
    Check(Choose() == first.Id, "One designated recipient permits Decimal");
    state.Set(b, second.Id, true);
    Check(Choose() == null && Grid().Choose(Ids(), null, out var why) == null &&
        why == "Choose gyro in terminal", "Standby with tracking Off still prevents implicit selection");
    state.Select(b, second.Id, TargetChoice.Highlight(1));
    Check(Choose(first.Id) == first.Id && Choose(second.Id) == second.Id &&
        Choose(stock.Id) == null, "Only explicit members resolve on a multi-gyro grid");
    Check(gate.Arm(Choose(second.Id), true) && !gate.Arm(first.Id, true) && Choose(first.Id) == null,
        "A second request cannot preempt the terminal controller");
    Check(Grid().Standby(first.Id,true) && !Grid().Standby(second.Id,true) &&
        !Grid().Standby(stock.Id,false), "Standby applies only to additional designations");
    Check(!GridCoordinator.For(gate.Owner, false, true).Standby(first.Id,true) &&
        !GridCoordinator.For(gate.Owner, true, false).Standby(first.Id,true),
        "Reuse of an identity in another scene or grid does not imply standby");
    Check(Grid().ShowFeedback(second.Id,true) && !Grid().ShowFeedback(first.Id,true) &&
        !Grid().ShowFeedback(second.Id,false), "Hidden controller does not substitute a standby reticle");
    state.Select(a, first.Id, TargetChoice.Highlight(0));
    Check(first.Target == OreCatalog.Materials[0] && second.Target == OreCatalog.Materials[1] &&
        !gate.CanRelease(first.Id), "Standby selection leaves controller target and authority intact");
    gate.Hold(DrivePhase.Interface);
    Check(Grid().Standby(first.Id,true) && !gate.Pending && Choose(first.Id) == null,
        "UI pause preserves exclusive ownership without a pending command");
    for (int i=0; i<36; i++) gate.Tick(null,false,false,true,1d/60);
    Check(gate.Pending && gate.Consume(false,true,false,true)==TorqueRoute.Vanilla &&
        gate.Consume(true,true,false,true)==TorqueRoute.Rate &&
        gate.Consume(true,true,false,true)==TorqueRoute.Vanilla, "One grid command regardless of gyro count");
    state.Remove(a);
    Check(!gate.CanRelease(first.Id) && gate.Owner == second.Id &&
        GridCoordinator.TopologyChange(false,0) == null, "Standby removal preserves controller");
    var replacement = state.Observe(a);
    state.Set(a,replacement.Id,true);
    Check(replacement.Id != first.Id && replacement.Target == null &&
        Grid().Standby(replacement.Id,true), "Replacement has no inherited target or authority");
    Check(gate.CanRelease(second.Id) && gate.CanRelease(null), "Controller Off and pilot Off can release");
    state.Remove(b);
    gate.Stop("Gyro removed or tracking off");
    for (int i=0; i<60; i++) gate.Tick(null,false,false,true,1d/60);
    Check(!gate.Pending && gate.Owner == null && Choose(second.Id) == null,
        "Removal never promotes a standby or rebinds a stale terminal identity");
    foreach (var reason in new[] { GridCoordinator.TopologyChange(true,0),
        GridCoordinator.TopologyChange(false,2), "Manual takeover", "Target changed", "Session ended" })
    {
        state.Select(a,replacement.Id,TargetChoice.Highlight(3));
        Check(reason != null && gate.Arm(Choose(replacement.Id),true), $"Explicit engagement before {reason}");
        for (int i=0; i<36; i++) gate.Tick(null,false,false,true,1d/60);
        gate.Stop(reason!);
        Check(!gate.Pending && !gate.Tick(null,false,false,true,1d/60) && gate.Owner == null &&
            gate.Consume(true,true,false,true)==TorqueRoute.Vanilla, $"{reason} leaves no inherited command");
    }
}

static void CheckImpulseOwnership()
{
    var world = new object();
    var window = new ImpulseWindow<object, int>();
    int mass = 7, identical = 7;
    Check(!window.CanSolve(world), "No solver outside server update");
    window.Begin(world);
    Check(window.CanSolve(world) && !window.CanSolve(new object()), "Server scene identity required");
    window.Queue(11);
    Check(!window.CanSolve(world) && window.Grid == 11, "Only one solve outstanding");
    Check(window.Consume(ImpulseWindow<object,int>.SameStorage(in mass, in identical), true)
        == ImpulseRoute.Vanilla && window.Pending, "Equal mass on a different grid cannot consume the impulse");
    Check(window.Consume(ImpulseWindow<object,int>.SameStorage(in mass, in mass), true)
        == ImpulseRoute.Angular && !window.Pending, "Exact component routes once to native angular application");
    Check(window.Consume(true, true) == ImpulseRoute.Vanilla, "No second redirection");
    foreach (var reason in new[] { "Decimal Off", "pilot roll", "UI pause", "target loss" })
    {
        window.Begin(world);
        window.Queue(11);
        window.Cancel();
        Check(window.Consume(true, true) == ImpulseRoute.Discard, $"{reason} between solve and apply cancels queued impulse");
    }
    window.Begin(world);
    window.Queue(11);
    Check(window.Consume(true, false) == ImpulseRoute.Discard, "Authority loss discards matched command");
    window.Begin(world);
    window.Queue(11);
    window.End();
    Check(window.World == null && window.Grid == 0 && window.Consume(true,true) == ImpulseRoute.Vanilla,
        "Zero solve without apply expires and releases all references");
    window.Begin(world);
    window.Queue(11);
    window.Begin(world);
    Check(window.Consume(true,true) == ImpulseRoute.Vanilla, "Next tick cannot inherit an interrupted solve");
}

static void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS  {label}");
}

internal sealed class TestLease(Action release) : IDisposable
{
    public void Dispose() => release();
}
