using Roleplay;
using System.Diagnostics;
using System.Text.Json;
using static Roleplay.StatId;
using static Roleplay.ActionKind;

double now = 0;
var actor = Guid.NewGuid();
var source = Guid.NewGuid();
var other = Guid.NewGuid();
var audits = new List<AuditEntry>();
Request Req(long? revision = null, string who = "server", bool admin = false) =>
    new(who, Guid.NewGuid(), Guid.NewGuid(), "test", revision, admin);
Definition Def(StatId id) => new(id, "fixture", true, new(0,200), 100, 50, MaxChange.Clamp, Offline.Freeze, Offline.Freeze);
var health = Def(Health) with { Thresholds = [new("low",40,45)] };
var stamina = Def(Stamina) with { Resize = MaxChange.PreserveFraction };
var armor = Def(Armor);
Modifier Mod(string id, double amount, Operation op = Operation.Flat) => new(id, Armor, Parameter.Value, op, amount);
EffectSpec Buff(string id, double amount, double? duration) => new(id,1,Stacking.Add,duration,Timing.WallClock,Timing.Freeze,[Mod(id,amount)],2);
var effects = new EffectSpec[] {
    Buff("a",10,2), Buff("b",7,20), Buff("heal",0,0) with { Mods=[], Action=new(Health,4,0) },
    Buff("pulse",0,10) with { Mods=[], Action=new(Health,-3,1) },
    Buff("conditional",5,null) with { Condition=Health, RequiredThreshold="low" }
};
var rule = new Rule("weight",[Armor],new("bonus",Stamina,Parameter.Maximum,Operation.Flat,0),read=>read(Armor).Value-50);
var profile = new Profile("clone",1,[armor,health,stamina],effects,[rule],[new(Transition.Respawning,Health,75)]);
StatsService Service(Profile p=null, IStatsCommit writer=null) =>
    new(actor,p??profile,()=>now,(r,w)=>r.Actor=="server",writer,audits.Add);
StatView View(StatsService s,StatId id=Armor) => s.Read(id,out var v)==Outcome.Ok ? v : throw new Exception();
Command ApplyEffect(string id,Guid owner) => new(Apply,Source:owner,Id:id);
Command Equip(Modifier m) => new(Upsert,Source:source,Modifier:m);
Command Drop(Guid id) => new(RemoveSource,Source:id);
Command Damage(double delta) => new(Adjust,Health,delta);
void Assert(bool ok,string name) {
    if(!ok) throw new Exception(name);
    Console.WriteLine("PASS "+name);
}
bool Invalid(Action action) {
    try { action(); return false; } catch(ArgumentException) { return true; }
}
var s=Service();
Assert(Invalid(()=>new Profile("bad",1,[armor with { Base=300 }],[])) &&
    s.Apply(Req(),Damage(double.NaN)).Status==Outcome.Invalid &&
    s.Apply(Req(),Damage(double.PositiveInfinity)).Status==Outcome.Invalid && s.Revision==0,"01 validation");
Assert(s.Read(Pain,out _)==Outcome.NotSupported,"02 absent");
var mods=new[]{Equip(Mod("a",5)),Equip(Mod("b",0.5,Operation.Percent)),Equip(Mod("c",0.5,Operation.Multiply))};
s.Apply(Req(),mods);
var otherOrder=Service();
otherOrder.Apply(Req(),mods.Reverse().ToArray());
Assert(View(s)==View(otherOrder) && View(s).Value==41.25,"03 deterministic");
foreach(bool reverse in new[]{false,true}) {
    s=Service();
    s.Apply(Req(),ApplyEffect("a",source),ApplyEffect("b",other));
    s.Apply(Req(),Drop(reverse?other:source));
    Assert(View(s).Value==(reverse?60:57),"04 independent "+reverse);
    s.Apply(Req(),Drop(reverse?source:other));
    Assert(View(s).Value==50,"04 cleanup");
}
var r=Req();
var effect=ApplyEffect("a",source);
var first=s.Apply(r,effect);
Assert(first==s.Apply(r,effect) && View(s).Value==60 && s.Apply(r,Damage(1)).Status==Outcome.Conflict,"05 idempotent");
s.Apply(Req(),effect,effect,ApplyEffect("b",other));
Assert(View(s).Value==77,"06 cap");
now+=2;
Assert(View(s).Value==57,"07 expiry");
Assert(Invalid(()=>new Profile("cycle",1,[armor,stamina],[],[rule,rule with {Id="cycle",Inputs=[Stamina],Output=Mod("cycle",1)}])),"08 cycle");
Assert(View(s,Stamina).Maximum==107,"09 graph");
s=Service();
var changes=new List<StatEvent>();
s.Changed+=changes.Add;
s.Apply(Req(),ApplyEffect("conditional",source),Damage(-11));
s.Apply(Req(),Damage(3));
Assert(View(s).Value==55,"conditional");
s.Apply(Req(),Damage(-2));
s.Apply(Req(),Damage(6));
Assert(changes.Count(x=>x.Kind==ChangeKind.Enter)==1 && changes.Count(x=>x.Kind==ChangeKind.Exit)==1 && View(s).Value==50,"10 hysteresis");
s.Apply(Req(),new Command(SetBase,Stamina,150));
Assert(View(s,Stamina).Current==75,"11 resize");
var active=new Profile("active",1,[health with {Interval=0.25,Drain=2,Rates=new(0,10)}],[]);
double Run(int fps) {
    now=0;
    var server=Service(active);
    var scheduler=new StatUpdateScheduler();
    scheduler.Register(server);
    for(int i=1;i<=fps*3;i++) scheduler.Tick(now=(double)i/fps,1);
    return View(server,Health).Current;
}
Assert(Run(20)==44 && Run(60)==44,"12 elapsed time");
now=0;
var rate=Service(active);
now=0.125;
rate.Apply(Req(),Equip(new("drain",Health,Parameter.Drain,Operation.Override,4)));
now=0.25;
var partial=rate.Save();
var resume=Service(active);
resume.Load(partial,true,partial.SavedUtc);
now=0.375;
Assert(View(rate,Health).Value==48.75 && View(resume,Health).Value==48.75,"12 change rate and restore partial interval");
s=Service();
Assert(double.IsPositiveInfinity(s.Due),"13 idle");
s.Apply(Req(),ApplyEffect("pulse",source));
now+=12;
Assert(View(s,Health).Value==50,"14 skip expired");
s.Apply(Req(),effect);
var saved=JsonSerializer.Deserialize<Checkpoint>(JsonSerializer.Serialize(s.Save()));
var restart=Service();
restart.Load(saved,true,saved.SavedUtc.AddHours(1));
var reconnect=Service();
reconnect.Load(saved,false,saved.SavedUtc.AddHours(1));
Assert(View(restart).Value==60 && View(reconnect).Value==50 && Invalid(()=>restart.Load(saved,true,DateTime.UtcNow)),"15 reconnect/restart");
Assert(Invalid(()=>Service().Load(saved with {Values=[]},false,DateTime.UtcNow)),"16 corruption");
Assert(Invalid(()=>Service().Load(saved with {Schema=0},false,DateTime.UtcNow)),"17 schema");
Assert(s.Apply(Req(null,"client"),Damage(999)).Status==Outcome.Denied && View(s,Health).Value==50,"18 authorization");
Assert(new StatsStream(actor,Projection.Public,()=>true,Health).Build(s).Fields.Count==0,"19 public");
bool access=false;
Assert(new StatsStream(actor,Projection.Medical,()=>access,Health).Build(s).Closed,"20 exam");
var stream=new StatsStream(actor,Projection.Owner,()=>true,Health);
var cache=new StatsCache();
var frame=stream.Build(s);
cache.Bind(actor,Projection.Owner,frame.Stream);
cache.Receive(frame);
s.Apply(Req(),Drop(source));
Assert(stream.Build(s)==null,"hidden revision");
s.Apply(Req(),Damage(-1));
stream.Build(s);
s.Apply(Req(),Damage(-1));
Assert(!cache.Receive(stream.Build(s)) && cache.Receive(stream.Build(s,true)) && cache.TryGet(Health,out var hp) && hp==48,"21 resync");
cache.Bind(other,Projection.Owner,Guid.NewGuid());
cache.Receive(frame);
Assert(!cache.TryGet(Health,out _),"21 session");
var life=new Command(Lifecycle,Token:Guid.NewGuid(),Life:Transition.Respawning);
s.Apply(Req(),life);
s.Apply(Req(),Damage(-1));
s.Apply(Req(),life);
Assert(View(s,Health).Value==74,"22 lifecycle");
s.Apply(Req(),Equip(Mod("equipment",9)),Equip(Mod("equipment",9)));
s.Apply(Req(),Drop(other));
Assert(View(s).Value==59,"23 equipment");
var writer=new FakeInventory();
var medical=Service(null,writer);
int published=0;
medical.Changed+=_=>published++;
Assert(medical.Apply(Req(),Damage(10)).Status==Outcome.CommitFailed && View(medical,Health).Value==50 && writer.Items==1,"24 rollback");
Assert(published==0,"28 post commit");
writer.Accept=true;
var heal=Req();
medical.Apply(heal,Damage(10));
medical.Apply(heal,Damage(10));
Assert(writer.Items==0 && View(medical,Health).Value==60 && published==1,"24 shared commit");
s.Apply(Req(null,"client",true),Damage(10));
s.Apply(Req(null,"server",true),Damage(10));
Assert(audits.Count==2 && audits[0].Result.Status==Outcome.Denied && audits[1].After[Health].Value==84,"25 audit");
var limited=Service(new Profile("limited",1,[armor],[]));
Assert(limited.Apply(Req(),ApplyEffect("pulse",source)).Status==Outcome.NotSupported,"26 compatibility");
s=Service();
s.Apply(Req(),ApplyEffect("pulse",source));
now+=1;
saved=s.Save();
var loaded=Service();
loaded.Load(saved,true,DateTime.UtcNow);
Assert(View(loaded,Health).Value==47,"29 no duplicate pulse");
now+=1;
Assert(View(loaded,Health).Value==44,"29 next pulse");
s.Read(Health,out _);
var version=s.Revision;
s.Apply(Req(version),Damage(1));
Assert(s.Apply(Req(version),Damage(5)).Status==Outcome.Conflict,"30 stale version");
var physiology=new Profile("fixture.physiology",1,Enum.GetValues<StatId>().Select(id=>id==Health?health:Def(id)),effects,
    [new("fatigue",[Fatigue],new("limit",Stamina,Parameter.Maximum,Operation.Flat,0),read=>-read(Fatigue).Current)]);
var body=Service(physiology);
var instant=Req();
body.Apply(instant,ApplyEffect("heal",source));
body.Apply(instant,ApplyEffect("heal",source));
Assert(View(body,Health).Current==54 && body.Save().Effects.Length==0,"instant and nine-stat fixture");
body.Apply(Req(),new Command(Adjust,Fatigue,10));
Assert(View(body,Stamina).Maximum==40,"physiology fixture");
// Temporary adapters: only authoritative movement can spend stamina. No sprint or cost in the live profile.
void Move(bool authorized, double distance, double elapsed) {
    if(authorized && distance>0) body.Apply(Req(),new Command(Adjust,Stamina,-elapsed*2));
}
Move(false,2,1);
Move(true,0,1);
Assert(View(body,Stamina).Current==40,"movement idle");
Move(true,10,1);
Assert(View(body,Stamina).Current==38,"movement confirmed");
var exam=new StatsStream(actor,Projection.Medical,()=>access,Pain);
access=true;
var diagnostic=exam.Build(body);
cache.Bind(actor,Projection.Medical,diagnostic.Stream);
cache.Receive(diagnostic);
access=false;
cache.Receive(exam.Build(body));
Assert(!cache.TryGet(Pain,out _) && exam.Build(body)==null,"medical revocation");
foreach(int players in new[]{32,64}) {
    now=0;
    var scheduler=new StatUpdateScheduler();
    var group=Enumerable.Range(0,players).Select(_=>Service(active)).ToArray();
    var streams=group.Select(_=>new StatsStream(actor,Projection.Owner,()=>true,Health)).ToArray();
    var versions=group.Select(_=>-1L).ToArray();
    foreach(var server in group) scheduler.Register(server);
    long bytes=0;
    double lag=0;
    var cpu=Process.GetCurrentProcess();
    var start=cpu.TotalProcessorTime;
    long alloc=GC.GetAllocatedBytesForCurrentThread();
    for(int tick=0;tick<600;tick++) {
        now=tick/60.0;
        scheduler.Tick(now,8);
        for(int i=0;i<players;i++) {
            lag=Math.Max(lag,now-group[i].Due);
            if(group[i].Due<=now || group[i].Revision==versions[i]) continue;
            versions[i]=group[i].Revision;
            var update=streams[i].Build(group[i]);
            if(update!=null) bytes+=JsonSerializer.SerializeToUtf8Bytes(update).Length;
        }
    }
    Console.WriteLine($"27 synthetic n={players} 10s CPU={(cpu.TotalProcessorTime-start).TotalMilliseconds}ms alloc={GC.GetAllocatedBytesForCurrentThread()-alloc} JSON={bytes}B queueLag={lag:F4}s");
}
GameplayTests.Run();
sealed class FakeInventory : IStatsCommit {
    public int Items=1;
    public bool Accept;
    public bool Commit(Checkpoint data,AppliedRequest request) {
        if(!Accept || Items<1) return false;
        Items--;
        return true;
    }
}
