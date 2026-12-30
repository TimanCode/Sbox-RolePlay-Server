using System;
using System.Collections.Generic;
using System.Linq;
using static Roleplay.StatId;

namespace Roleplay;

public record LabSave( Checkpoint Stats, Condition Body, Guid[] Events );
internal sealed class Physiology
{
	readonly StatsService stats;
	readonly LabRules rules;
	readonly HashSet<Guid> events;
	internal Condition Body { get; private set; }
	internal Func<bool> Protected;
	internal bool Vacuum { get; private set; }
	internal bool Sealed { get; private set; }

	internal Physiology( StatsService service, LabRules config, LabSave save = null )
	{
		stats = service;
		rules = config;
		rules.Validate();
		Body = save?.Body ?? new();
		events = new( save?.Events ?? [] );
		if ( save != null )
		{
			var time = Math.Clamp( (DateTime.UtcNow - save.Stats.SavedUtc).TotalSeconds, 0, 3600 );
			Commit( Body, [Delta( Fatigue, -time * 0.02 )] );
		}
	}

	internal LabSave Save() => new( stats.Save(), Body, events.ToArray() );
	StatView View( StatId id ) => stats.CurrentView( id );
	double Value( StatId id ) => View( id ).Value;
	static Command Delta( StatId id, double amount ) => new( ActionKind.Adjust, id, amount );
	double Load => 1 + Body.Plates.Count( p => p.Worn ) * 0.03 + Value( Fatigue ) / 200 +
		Value( Pain ) / 200 + Body.Wounds.Length * 0.05 + (Value( Thirst ) < 50 ? 0.3 : 0) +
		(Value( Hunger ) < 25 ? 0.2 : 0) + (Value( Oxygen ) < 50 ? 0.4 : 0);
	internal bool CanRun => Body.Alive && !Body.Exhausted && !Body.Limp && Value( Stamina ) > 0;
	internal bool CanJump => CanRun && Value( Stamina ) >= rules.JumpCost * Load;
	internal float Speed => (float)((Body.Limp ? 0.55 : 1) * (1 - Value( Pain ) / 400) *
		(Value( BloodLoss ) >= 30 || Value( Oxygen ) < 50 || Math.Min( Value( Hunger ), Value( Thirst ) ) < 10 ? 0.75 : 1));
	internal float Effort => (float)Math.Clamp( 0.6 + Value( Stamina ) / View( Stamina ).Maximum * 1.6, 0.6, 1 );
	bool Critical( double blood, double air ) => blood >= rules.CriticalLoss || air <= rules.CriticalAir;
	bool Safe( Condition b, double loss, double air ) => b.Bleeding == 0 && loss < rules.CriticalLoss - 5 &&
		air > rules.CriticalAir + 5 && (!Vacuum || Sealed) && !RespiratoryFailure( b );
	static bool RespiratoryFailure( Condition b ) => b.Wounds.Any( w => w.Site == Zone.Chest && w.Severity >= 35 );

	bool Commit( Condition next, List<Command> changes, Guid id = default, bool fatal = false, bool? vacuum = null, bool? seal = null )
	{
		if ( id != default && events.Contains( id ) ) return false;
		double Predicted( StatId stat )
		{
			double n = View( stat ).Current;
			foreach ( var c in changes )
				if ( c.Kind == ActionKind.Adjust && c.Stat == stat ) n += c.Amount;
			return Math.Clamp( n, 0, 100 );
		}
		if ( Body.Alive && Protected?.Invoke() == true )
		{
			changes.RemoveAll( c => c.Stat == Health && c.Amount < 0 );
			fatal = false;
		}
		double hp = Predicted( Health ), blood = Predicted( BloodLoss ), air = Predicted( Oxygen );
		if ( fatal || next.Down && next.Vitality <= 0 )
			next = next with { Stage = Transition.Dead, Episode = Guid.NewGuid(), Wait = rules.RespawnWait,
				Stable = false, Vitality = 0, Unconscious = true, Help = false };
		else if ( next.Alive && Protected?.Invoke() != true && (hp <= 0 || Critical( blood, air )) )
			next = next with { Stage = Transition.Incapacitated, Vitality = 100, Episode = Guid.NewGuid() };
		if ( next.Down )
			next = next with { Unconscious = next.Vitality <= 35 || blood >= 60 || air <= 5,
				Stable = next.Stable && Safe( next, blood, air ) && !((vacuum ?? Vacuum) && !(seal ?? Sealed)) };
		double energy = Body.Stage == Transition.Respawning ? 100 : Predicted( Stamina );
		if ( energy <= 0 && !next.Exhausted )
		{
			next = next with { Exhausted = true };
			changes.Add( Delta( Fatigue, 2 ) );
		}
		else if ( energy >= View( Stamina ).Maximum * rules.Unlock / 100 ) next = next with { Exhausted = false };
		double pain = Math.Clamp( next.Wounds.Sum( w => w.Severity ) - (next.Relief > 0 ? 50 : 0), 0, 100 );
		if ( pain != Predicted( Pain ) ) changes.Add( Delta( Pain, pain - Predicted( Pain ) ) );
		if ( next.Protection != Predicted( Armor ) ) changes.Add( Delta( Armor, next.Protection - Predicted( Armor ) ) );
		if ( changes.Count == 0 ) changes.Add( Delta( Health, 0 ) );
		if ( next.Stage != Body.Stage )
			changes.Add( new( ActionKind.Lifecycle, Token: Guid.NewGuid(), Life: next.Stage ) );
		return stats.ApplyBatch( new( "lab", Guid.NewGuid(), Guid.NewGuid(), "physiology" ), changes.ToArray(), () =>
		{
			Body = next;
			Vacuum = vacuum ?? Vacuum;
			Sealed = seal ?? Sealed;
			if ( id != default ) events.Add( id );
		}, true ).Status == Outcome.Ok;
	}

	static double Excess( double elapsed, double delay ) => Math.Max( 0, elapsed - delay );
	internal void Refresh( bool hurt )
	{
		if ( Body.Alive || Body.Down )
			Commit( hurt ? Body with { HurtDelay = 10 } : Body, [] );
	}

	internal void Tick( double dt, Activity activity, bool jumped = false, double ladderSpeed = 1 )
	{
		if ( !double.IsFinite( dt ) || dt <= 0 ) return;
		var b = Body;
		if ( !b.Alive && !b.Down )
		{
			if ( b.Wait > 0 ) Body = b with { Wait = b.Wait <= dt + 1e-6 ? 0 : b.Wait - dt };
			return;
		}

		double cost = activity switch
		{
			Activity.Run => rules.RunCost, Activity.Crouch or Activity.Crawl => 2,
			Activity.Ladder => 6 * Math.Clamp( ladderSpeed, 0, 1 ), _ => 0
		};
		double rest = activity switch
		{
			Activity.Walk => 0.45, Activity.Idle => 1, Activity.Sit => 1.4,
			Activity.Rest or Activity.Sleep => 2, _ => 0
		};
		// Running only drains a third of its activity cost from stamina; hunger/fatigue still use the full cost.
		double staminaCost = activity == Activity.Run ? cost * rules.RunStaminaScale : cost;
		double effort = jumped ? rules.JumpCost : staminaCost * dt;
		double energy = effort > 0 ? -effort * Load : b.Down ? 0 : rules.Recovery * rest *
			Excess( dt, b.RestDelay ) / Load * (Value( Hunger ) < 50 ? 0.6 : 1) * (Value( BloodLoss ) > 15 ? 0.7 : 1);
		double hunger = Value( Hunger ), water = Value( Thirst ), blood = Value( BloodLoss ), air = Value( Oxygen );
		double foodTime = hunger <= 0 ? b.HungerTime + dt : 0;
		double waterTime = water <= 0 ? b.ThirstTime + dt : 0;
		double harm = Math.Min( dt, Excess( foodTime, rules.NeedGrace ) ) + Math.Min( dt, Excess( waterTime, rules.NeedGrace ) );
		double fatigueRate = !b.Alive ? 0 : rest > 1 ? activity == Activity.Sleep ? -1 : -0.15 * rest :
			0.004 + cost * Load * 0.01 + (Math.Min( hunger, water ) < 10 ? 0.05 : 0);
		var changes = new List<Command> { Delta( Stamina, energy ), Delta( Fatigue, dt * fatigueRate ),
			Delta( Hunger, -rules.HungerRate * dt * (1 + cost / 10) ),
			Delta( Thirst, -rules.ThirstRate * dt * (1 + cost / 10) ) };
		double oxygenRate = Vacuum && !Sealed ? -10 : RespiratoryFailure( b ) ? -3 : air < 100 ? 12 : 0;
		if ( oxygenRate != 0 ) changes.Add( Delta( Oxygen, oxygenRate * dt ) );
		if ( b.Bleeding > 0 ) changes.Add( Delta( BloodLoss, b.Bleeding * dt ) );
		else if ( blood > 0 && (b.Alive || b.Stable) && !b.Serious ) changes.Add( Delta( BloodLoss, -0.06 * dt ) );
		double hp = Value( Health );
		if ( b.Alive && harm > 0 ) changes.Add( Delta( Health, -harm ) );
		else if ( b.Alive && b.Bleeding == 0 && !b.Serious && Math.Min( hunger, water ) >= 10 && hp >= 60 && hp < 90 )
			changes.Add( Delta( Health, Math.Min( 90 - hp, Excess( dt, b.HurtDelay ) * 0.35 ) ) );

		double vitality = b.Vitality;
		if ( b.Down )
		{
			vitality -= harm;
			if ( !b.Stable ) vitality -= dt * (rules.VitalityDrain + b.Bleeding + (b.Serious ? 1 : 0) +
				(air <= rules.CriticalAir ? 4 : 0) + (blood >= 60 ? 2 : 0));
		}
		Commit( b with { RestDelay = effort > 0 ? rules.Delay : Excess( b.RestDelay, dt ),
			HurtDelay = harm > 0 ? 10 : Excess( b.HurtDelay, dt ), Relief = Excess( b.Relief, dt ),
			Vitality = Math.Max( 0, vitality ), HungerTime = foodTime, ThirstTime = waterTime }, changes );
	}

	// Only called with confirmed server events. The offline lab supplies the missing modules.
	internal bool Confirm( Guid id, LabAction action, Zone site = Zone.Leg, double amount = 25, Guid wound = default )
	{
		var b = Body;
		if ( id == default || events.Contains( id ) || !b.Alive && !b.Down || !Enum.IsDefined( site ) ||
			!double.IsFinite( amount ) || amount <= 0 || amount > 1000 ) return false;
		var changes = new List<Command>();
		switch ( action )
		{
			case LabAction.Hit:
			case LabAction.Fatal:
				if ( Protected?.Invoke() == true ) return false;
				var plate = b.Plates.FirstOrDefault( p => p.Site == site && p.Worn );
				double absorbed = Math.Min( amount * 0.5, plate?.Durability ?? 0 );
				double damage = amount - absorbed;
				if ( plate != null ) b = b with { Plates = b.Plates.Select( p => p == plate ?
					p with { Durability = p.Durability - absorbed } : p ).ToArray() };
				if ( b.Alive ) changes.Add( Delta( Health, -damage ) );
				else b = b with { Vitality = Math.Max( 0, b.Vitality - damage ) };
				b = b with { HurtDelay = 10, Stable = false };
				if ( damage >= 10 ) b = b with { Wounds = [..b.Wounds, new( id, site, damage, damage / 25 )] };
				// Fatal represents the test combat adapter's confirmed lethal impact after protection.
				return Commit( b, changes, id, action == LabAction.Fatal && damage >= 100 && site is Zone.Head or Zone.Chest );
			case LabAction.Bandage:
			case LabAction.Treat:
				if ( !b.Wounds.Any( w => w.Id == wound ) ) return false;
				b = b with { Wounds = action == LabAction.Treat ? b.Wounds.Where( w => w.Id != wound ).ToArray() :
					b.Wounds.Select( w => w.Id == wound ? w with { Bleed = 0 } : w ).ToArray() };
				break;
			case LabAction.Analgesic: b = b with { Relief = 15 }; break;
			case LabAction.Transfusion: changes.Add( Delta( BloodLoss, -30 ) ); break;
			case LabAction.Stabilize:
			case LabAction.Revive:
				if ( !b.Down || !Safe( b, Value( BloodLoss ), Value( Oxygen ) ) ) return false;
				if ( action == LabAction.Stabilize ) b = b with { Stable = true };
				else
				{
					if ( !b.Stable ) return false;
					b = b with { Stage = Transition.Alive, Vitality = 0, Episode = default, Unconscious = false, Stable = false, Help = false };
					changes.Add( Delta( Health, Math.Max( 0, 25 - Value( Health ) ) ) );
					changes.Add( Delta( Stamina, Math.Max( 0, 20 - Value( Stamina ) ) ) );
				}
				break;
			case LabAction.Food when b.Alive:
				changes.Add( Delta( Hunger, 35 ) ); b = b with { HungerTime = 0 }; break;
			case LabAction.Drink when b.Alive:
				changes.Add( Delta( Thirst, 40 ) ); b = b with { ThirstTime = 0 }; break;
			case LabAction.Helmet when b.Alive:
				b = b with { Plates = b.Plates.Select( p => p.Site == Zone.Head ? p with { Worn = !p.Worn } : p ).ToArray() }; break;
			case LabAction.Repair when b.Alive:
				b = b with { Plates = b.Plates.Select( p => p with { Durability = 100 } ).ToArray() }; break;
			case LabAction.Vacuum: return Commit( b, changes, id, vacuum: !Vacuum );
			case LabAction.Seal: return Commit( b, changes, id, seal: !Sealed );
			case LabAction.Help when b.Down && b.CanSpeak && !b.Help: b = b with { Help = true }; break;
			default: return false;
		}
		return Commit( b, changes, id );
	}

	internal bool Respawn( Guid death, Guid request, Func<bool> place )
	{
		var dead = Body;
		if ( dead.Stage != Transition.Dead || dead.Wait > 0 || dead.Episode != death ||
			request == default || events.Contains( request ) ) return false;
		Body = dead with { Stage = Transition.Respawning };
		try
		{
			if ( !place() ) return false;
			var changes = new List<Command> { new( ActionKind.Lifecycle, Token: request, Life: Transition.Respawning ) };
			foreach ( var id in Enum.GetValues<StatId>() )
				if ( id != Armor && id != Pain && id != Stamina ) changes.Add( Delta( id, (id is Fatigue or BloodLoss ? 0 : 100) - View( id ).Current ) );
			return Commit( new() { Plates = dead.Plates }, changes, request, vacuum: false, seal: false );
		}
		finally { if ( Body.Stage == Transition.Respawning ) Body = dead; }
	}
}
