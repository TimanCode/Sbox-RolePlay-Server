using Roleplay;
using System.Text.Json;
using static Roleplay.StatId;
using static Roleplay.LabAction;

static class GameplayTests
{
    static void Check(bool ok,string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS gameplay " + name);
    }

    public static void Run()
    {
        StatsService service = null;
        Physiology sim = null;
        void Start(LabSave save = null)
        {
            service = new(save?.Stats.Character ?? Guid.NewGuid(), LabRules.ProfileForLab(), () => 0, (r,w) => r.Actor == "lab");
            if (save != null) service.Load(save.Stats,false,DateTime.UtcNow);
            sim = new(service,new(),save);
        }
        void Reload() => Start(JsonSerializer.Deserialize<LabSave>(JsonSerializer.Serialize(sim.Save())));
        double Get(StatId id) => service.CurrentView(id).Current;
        void Set(StatId id,double n)
        {
            service.Apply(new("lab",Guid.NewGuid(),Guid.NewGuid(),"test"),new Command(ActionKind.Adjust,id,n-Get(id)));
            sim.Refresh(id==Health);
        }
        bool Do(LabAction a,Zone z=Zone.Leg,double n=25,Guid wound=default) => sim.Confirm(Guid.NewGuid(),a,z,n,wound);
        void Wait(double dt) => sim.Tick(dt,Activity.Idle);
        Start();
        Set(Health,0);
        var episode=sim.Body.Episode;
        Wait(2);
        Set(Health,20);
        Check(sim.Body.Down && sim.Body.Vitality==96 && sim.Body.CanCrawl && sim.Body.CanSpeak && !sim.Body.CanFight,"T01/05/06/07/11 down");
        Set(Health,0);
        Reload();
        Check(sim.Body.Episode==episode && sim.Body.Vitality==96,"T04/36 persistent episode");
        Check(Do(Stabilize),"stabilize");
        Wait(4);
        Check(sim.Body.Vitality==96 && Get(Health)==0,"T09/14 stable");
        Do(Hit,Zone.Leg,40);
        Check(!sim.Body.Stable && sim.Body.Limp && !Do(Revive),"injury destabilizes");
        Wait(1);
        Check(sim.Body.Vitality<74,"T08 bleed");
        Do(Bandage,wound:sim.Body.Wounds.Single().Id);
        Check(Do(Stabilize) && Do(Revive) && sim.Body.Limp && Get(Health)==25,"T12 revive");
        Start();
        Do(Vacuum);
        Wait(9);
        Check(sim.Body.Down && Get(Health)==100,"T03 hypoxia");
        Wait(1);
        Check(sim.Body.Unconscious && !sim.Body.CanSpeak && !sim.Body.CanCrawl && !Do(Help),"T05 unconscious");
        Do(Seal);
        Wait(10);
        Check(sim.Body.Down && Get(Oxygen)==100,"T32 protected");
        Wait(60);
        Check(sim.Body.Stage==Transition.Dead && !Do(Revive),"T10/13 death");
        Start();
        var eventId=Guid.NewGuid();
        Check(sim.Confirm(eventId,Fatal,Zone.Head,220) && !sim.Confirm(eventId,Fatal,Zone.Head,220),"T02 death once");
        var death=sim.Body.Episode;
        var request=Guid.NewGuid();
        Check(!sim.Respawn(death,request,()=>true),"T34 early");
        Wait(6);
        Reload();
        Check(sim.Body.Stage==Transition.Dead && sim.Body.Episode==death,"T33/36 dead");
        Check(!sim.Respawn(death,request,()=>false) && sim.Body.Stage==Transition.Dead,"T39 failed placement");
        Check(sim.Respawn(death,request,()=>!sim.Respawn(death,Guid.NewGuid(),()=>true)) &&
            !sim.Respawn(death,request,()=>true) && sim.Body.Alive && Get(Health)==100,"T35 manual once");
        Start();
        Do(Hit,Zone.Arm,10);
        Check(Get(Armor)==100,"T16 uncovered");
        Do(Hit,Zone.Head,40);
        var protection=Get(Armor);
        Do(Helmet);
        Do(Hit,Zone.Head,10);
        Do(Helmet);
        Check(Get(Armor)==protection && protection<100,"T17 re-equip");
        Do(Repair);
        Check(Get(Armor)==100,"T18 repair");
        Start();
        Do(Hit,Zone.Leg,40);
        Do(Hit,Zone.Arm,20);
        Wait(2);
        Check(Math.Abs(Get(BloodLoss)-3.2)<0.001 && Get(Health)==60,"T28 additive");
        Do(Bandage,wound:sim.Body.Wounds[0].Id);
        Check(sim.Body.Wounds.Length==2 && sim.Body.Bleeding==0.8 && Get(BloodLoss)==3.2,"T29 bandage");
        Do(Analgesic);
        Check(sim.Body.Limp && Get(Pain)==0,"T30 structural");
        Do(Treat,wound:sim.Body.Wounds[1].Id);
        Wait(16);
        Check(Get(Pain)==20 && Get(Health)>60,"T30 current pain");
        Set(Health,95);
        Wait(60);
        Check(Get(Health)==95,"T15 ceiling");
        Start();
        Wait(2);
        Check(Get(Stamina)==100 && Get(Oxygen)==100,"T19/31 idle");
        sim.Tick(0.01,Activity.Air,true);
        var energy=Get(Stamina);
        Wait(1);
        Check(energy<100 && Get(Stamina)==energy,"T20/23 jump delay");
        sim.Tick(12,Activity.Run);
        Check(!sim.CanRun && !sim.CanJump && Get(Stamina)==0 && Get(Health)==100,"T21 exhaustion");
        Wait(3);
        Check(!sim.CanRun && Get(Stamina)>0,"T22 locked");
        Wait(5);
        Check(sim.CanRun,"T22 recovered");
        Set(Fatigue,80);
        Check(service.CurrentView(Stamina).Maximum<100 && sim.Body.Alive,"T27 fatigue");
        Set(Hunger,0);
        Set(Thirst,0);
        Reload();
        Wait(30);
        Check(Get(Health)==100 && Get(Thirst)==0,"T26 frozen / grace");
        Wait(1);
        Check(Get(Health)==98,"T25 needs");
        Check(sim.Confirm(eventId,Food) && !sim.Confirm(eventId,Food) && Do(Drink) && Get(Hunger)==35 &&
            Get(Thirst)==40 && Get(Health)==98,"T24/39 consume once");
        Set(BloodLoss,50);
        Check(sim.Body.Down && Get(Health)>0,"T03 blood loss");
        foreach (var n in new[]{32,64})
        {
            var group=Enumerable.Range(0,n).Select(_=>{Start();return sim;}).ToArray();
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var alloc=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<100;i++) foreach(var player in group) player.Tick(0.1,Activity.Run);
            Console.WriteLine($"gameplay synthetic n={n} 10s {watch.ElapsedMilliseconds}ms alloc={GC.GetAllocatedBytesForCurrentThread()-alloc}");
        }
    }
}
