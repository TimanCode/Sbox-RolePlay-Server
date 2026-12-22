var scene = Game.ActiveScene;
if (!Game.IsPlaying || scene.Name != "character_lab" || Networking.IsActive)
    throw new InvalidOperationException("Run in a fresh offline character_lab Play session.");
var p = scene.GetAllComponents<Roleplay.CharacterMovement>().Single();
if (p.Ack > 360 || p.WorldPosition.Distance(new Vector3(-112,-112,0)) > 4) throw new InvalidOperationException("Fresh lab required.");
var cam = p.GetComponent<Roleplay.CharacterCamera>();
var stats = p.GetComponent<Roleplay.CharacterStats>();
var a = Guid.NewGuid();
var b = Guid.NewGuid();
var stat = Roleplay.StatId.Armor;
double Armor() => stats.Reader.Read(stat, out var view) == Roleplay.Outcome.Ok ? view.Value : -1;
void Remove(Guid source) => stats.LabCommand(new Roleplay.Command(Roleplay.ActionKind.RemoveSource, Source: source));
var checks = new Dictionary<string, bool>();
var origin = p.WorldPosition;
float CameraDistance() => scene.Camera.WorldPosition.Distance(p.WorldPosition + Vector3.Up * 64);
cam.Cycle();
await Task.Delay(130);
checks["View blend"] = CameraDistance() > 106 && CameraDistance() < 185;
await Task.Delay(350);
checks["Far view"] = Math.Abs(CameraDistance() - 185) < 1;
cam.Cycle();
await Task.Delay(450);
checks["First person"] = cam.FirstPerson && origin.Distance(p.WorldPosition)<0.1f && scene.Camera.WorldPosition.Distance(origin)<65;
cam.Cycle();
await Task.Delay(450);
checks["Near view"] = Math.Abs(CameraDistance() - 105) < 1;
cam.Enabled = false;
async Task Drive(Vector3 v, int flags = 0, float yaw = 0, int frames = 12){
for(int i = 0;i<frames;i++){p.Send(v, new Angles(0, yaw, 0), flags);await Task.Delay(30);}
}
try
{
    for (int i=0; i<3; i++)
        stats.LabCommand(new Roleplay.Command(Roleplay.ActionKind.Apply, Source:a, Id:"lab.stack"));
    stats.LabCommand(new Roleplay.Command(Roleplay.ActionKind.Apply, Source:b, Id:"lab.short"));
    checks["Stack"] = Armor() == 73;
    await Drive(Vector3.Zero, 0, 85);
    checks["Expiry"] = Armor() == 80;
    checks["Owner"] = stats.TryGetOwnerValue(stat, out var armor) && armor == 80;
    Remove(a);
    checks["Remove"] = Armor() == 100;
    checks["Idle yaw"] = Math.Abs(p.WorldRotation.Angles().yaw)<1;
    await Drive(Vector3.Left);
    checks["Free"] = p.WorldRotation.Forward.y>0.95 && p.WorldPosition.y>origin.y;
    await Drive(Vector3.Left, 16);
    checks["Aim"] = p.WorldRotation.Forward.x>0.95 && p.Velocity.y>0;
    p.Restrict(a, true);
    p.Restrict(b, true);
    p.Restrict(a, false);
    await Drive(Vector3.Forward);
    checks["Blocked"] = p.Velocity.WithZ(0).Length<0.1;
    p.Restrict(b, false);
    var human = scene.GetAllComponents<SkinnedModelRenderer>().Single(x => x.GameObject.Name == "Human");
    await Drive(Vector3.Zero, 8, 0, 1);
    await Task.Delay(140);
    checks["Jump"] = p.WorldPosition.z>10;
    checks["Jump pose"] = !human.UseAnimGraph && human.Sequence.Name is "Airborne_Up" or "Airborne_C";
    bool landed = false;
    bool blended = false;
    for (int i = 0; i < 40; i++)
    {
        await Task.Delay(32);
        landed |= p.Mode == Roleplay.Locomotion.Grounded && !human.UseAnimGraph &&
            human.Sequence.Name == "Land_Standing" && human.Sequence.TimeNormalized > 0.65f;
        blended |= landed && human.UseAnimGraph && human.SceneModel.HasBoneOverrides();
    }
    checks["Landing animation"] = landed && human.UseAnimGraph;
    checks["Landing blend"] = blended && !human.SceneModel.HasBoneOverrides();
    checks["Land"] = p.Mode == Roleplay.Locomotion.Grounded;
    p.WorldPosition = new Vector3(135, -112, 2);
    await Drive(Vector3.Forward);
    checks["Climb"] = p.Mode == Roleplay.Locomotion.Ladder && p.WorldPosition.z>10;
    checks["Climb up"] = !human.UseAnimGraph && human.Sequence.Name == "Climb_Up";
    await Drive(Vector3.Zero, 0, 0, 5);
    checks["Climb hold"] = human.Sequence.Name == "Climb_Idle";
    float height = p.WorldPosition.z;
    await Drive(Vector3.Backward, 0, 0, 5);
    checks["Climb down"] = human.Sequence.Name == "Climb_Down" && p.WorldPosition.z < height && p.WorldRotation.Forward.x > 0.99f;
    await Drive(Vector3.Zero, 0, 180, 4);
    checks["Detach"] = p.Mode != Roleplay.Locomotion.Ladder &&
        (human.UseAnimGraph || human.Sequence.Name is "Falling" or "Land_Standing");
    await Task.Delay(800);
    checks["Return to locomotion"] = p.Mode == Roleplay.Locomotion.Grounded && human.UseAnimGraph;
    p.KnockDown(0.55f);
    await Task.Delay(250);
    checks["Ragdoll"] = p.Mode == Roleplay.Locomotion.Ragdoll && scene.GetAllComponents<ModelPhysics>().Any(x => x.Bodies.Any());
    await Task.Delay(650);
    checks["Recovery"] = p.Mode == Roleplay.Locomotion.Grounded && !scene.GetAllComponents<ModelPhysics>().Any();
    var look = p.GetComponent<Roleplay.CharacterPresentation>();
    look.Wear("models/clone_attachments/belt_pouches/belt_pouches.vmdl");
    await Task.Delay(150);
    var outfit = scene.GetAllComponents<SkinnedModelRenderer>().Single(x => x.GameObject.Name == "Outfit");
    checks["Equip"] = outfit.Enabled && !outfit.Model.IsError;
    look.Wear("models/missing_lab_outfit.vmdl");
    await Task.Delay(150);
    checks["Fallback"] = scene.GetAllComponents<SkinnedModelRenderer>().Any(x => x.Model?.Name == "models/citizen_human/human.vmdl" && x.Enabled) && !outfit.Enabled && look.Outfit.EndsWith("missing_lab_outfit.vmdl");
    look.Wear("");
    var presentation = p.GetComponent<Roleplay.CharacterPresentation>();
    await Drive(Vector3.Zero, 4, 0, 2);
    checks["Crouch blend"] = presentation.Stance > 0 && presentation.Stance < 1;
    await Drive(Vector3.Zero, 4);
    p.WorldPosition = new Vector3(50, 130, 0.1f);
    await Drive(Vector3.Zero);
    checks["Ceiling"] = p.Duck;
    p.WorldPosition = origin;
    await Drive(Vector3.Zero);
    checks["Stand"] = !p.Duck;
    uint ack = p.Ack;
    p.Send(Vector3.Forward*5, default, 0);
    p.Send(Vector3.Zero, new Angles(0, float.NaN, 0), 0);
    await Task.Delay(100);
    checks["Reject"] = p.Ack == ack;
    await Drive(Vector3.Forward);
    checks["Walk 60"] = p.Gait == Roleplay.Gait.Walk && Math.Abs(p.Velocity.x - 60) < 1;
    await Drive(Vector3.Forward, Roleplay.CharacterMovement.Run, 0, 2);
    checks["Accelerate"] = p.Velocity.x > 60 && p.Velocity.x < 185;
    await Drive(Vector3.Forward, Roleplay.CharacterMovement.Run);
    checks["Run 185"] = p.Gait == Roleplay.Gait.Run && Math.Abs(p.Velocity.x - 185) < 1;
    await Drive(Vector3.Forward);
    checks["Release Shift"] = p.Gait == Roleplay.Gait.Walk && Math.Abs(p.Velocity.x - 60) < 1;
    await Task.Delay(800);
    checks["Timeout"] = p.Gait == Roleplay.Gait.Idle && p.Velocity.WithZ(0).Length<0.1f;
    p.WorldPosition = new Vector3(-600, 0, 0.1f);
    await Drive(Vector3.Forward);
    await Drive(Vector3.Forward, Roleplay.CharacterMovement.Jump, 0, 1);
    var launch = p.Velocity.WithZ(0);
    var facing = p.WorldRotation.Forward;
    await Drive(Vector3.Zero, 0, 0, 5);
    checks["Jump preserves momentum"] = p.Velocity.WithZ(0).Distance(launch) < 0.1f;
    checks["Forward jump after release"] = p.Mode == Roleplay.Locomotion.Airborne &&
        !human.UseAnimGraph && human.Sequence.Name == "Jump_Standing";
    await Drive(Vector3.Forward, Roleplay.CharacterMovement.AimButton, 90, 4);
    checks["No air steering"] = p.Mode == Roleplay.Locomotion.Airborne &&
        p.Velocity.WithZ(0).Distance(launch) < 0.1f && p.WorldRotation.Forward.Dot(facing) > 0.999f;
    await Drive(Vector3.Zero, 0, 0, 2);
    await Task.Delay(1000);
    checks["Forward landing"] = p.Mode == Roleplay.Locomotion.Grounded && human.UseAnimGraph;
    await Drive(Vector3.Left);
    checks["Steering restored"] = p.Velocity.y > 50;
    return new {checks, p.WorldPosition, p.Mode, p.Ack};
}
finally
{
cam.Enabled = true;
Remove(a);
Remove(b);
p.Restrict(a, false);
p.Restrict(b, false);
}
