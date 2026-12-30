using System;
using System.Collections.Generic;
using System.Linq;
using static Roleplay.StatId;

namespace Roleplay;

public enum Zone { Head, Chest, Arm, Leg, Abdomen }
public enum Activity { Idle, Walk, Run, Crouch, Crawl, Ladder, Sit, Rest, Sleep, Air }
public enum LabAction { Hit, Fatal, Bandage, Treat, Analgesic, Transfusion, Stabilize, Revive, Food, Drink, Helmet, Repair, Vacuum, Seal, Help }
public record Wound( Guid Id, Zone Site, double Severity, double Bleed );
public record Plate( Zone Site, double Durability, bool Worn = true );
public record Condition
{
	public Transition Stage { get; init; }
	public Guid Episode { get; init; }
	public double Vitality { get; init; }
	public bool Stable { get; init; }
	public bool Unconscious { get; init; }
	public bool Help { get; init; }
	public double Wait { get; init; }
	public double HungerTime { get; init; }
	public double ThirstTime { get; init; }
	public double RestDelay { get; init; }
	public double HurtDelay { get; init; }
	public double Relief { get; init; }
	public bool Exhausted { get; init; }
	public Wound[] Wounds { get; init; } = [];
	public Plate[] Plates { get; init; } = [new( Zone.Head, 100 ), new( Zone.Chest, 100 ), new( Zone.Leg, 100 )];
	public double Bleeding => Wounds.Sum( w => w.Bleed );
	public bool Serious => Wounds.Any( w => w.Severity >= 35 );
	public bool Limp => Wounds.Any( w => w.Site == Zone.Leg );
	public bool Alive => Stage == Transition.Alive;
	public bool Down => Stage == Transition.Incapacitated;
	public bool CanSpeak => Alive || Down && !Unconscious;
	public bool CanCrawl => Down && !Unconscious && !Wounds.Any( w => w.Site == Zone.Leg && w.Severity >= 35 );
	public bool CanFight => Alive && !Wounds.Any( w => w.Site == Zone.Arm && w.Severity >= 35 );
	public double Protection => Plates.Sum( p => p.Worn ? p.Durability : 0 ) / Plates.Length;
}

public sealed record LabRules( double RunCost = 10, double JumpCost = 15, double Recovery = 8, double Delay = 2,
	double Unlock = 20, double RespawnWait = 5, double VitalityDrain = 2, double NeedGrace = 30,
	double HungerRate = 0.012, double ThirstRate = 0.02, double CriticalLoss = 45, double CriticalAir = 10,
	double RunStaminaScale = 1.0 / 3.0 )
{
	internal void Validate()
	{
		foreach ( double n in new[] { RunCost, JumpCost, Recovery, Delay, Unlock, RespawnWait, VitalityDrain,
			NeedGrace, HungerRate, ThirstRate, CriticalLoss, CriticalAir, RunStaminaScale } )
			Profile.Require( double.IsFinite( n ) && n >= 0 );
		Profile.Require( Unlock is > 0 and <= 100 && CriticalLoss is > 5 and <= 100 && CriticalAir < 95 &&
			JumpCost <= 100 && ThirstRate > HungerRate && Recovery > 0 );
	}

	internal static Profile ProfileForLab()
	{
		Definition Points( StatId id ) => new( id, "points", id is not (Fatigue or Pain or BloodLoss), new( 0, 100 ), 100,
			id is Fatigue or Pain or BloodLoss ? 0 : 100, MaxChange.Clamp, Offline.Freeze, Offline.Freeze );
		EffectSpec Bonus( string id, double amount, double seconds, Stacking policy, int cap ) =>
			new( id, 1, policy, seconds, Timing.WallClock, Timing.Drop,
				[new( id, Armor, Parameter.Value, Operation.Flat, amount )], cap, RemoveOn: [Transition.Respawning] );
		return new( "lab.clone", 2, Enum.GetValues<StatId>().Select( Points ),
			[Bonus( "lab.stack", -10, 5, Stacking.Add, 2 ), Bonus( "lab.short", -7, 0.2, Stacking.Replace, 1 )],
			[new( "capacity", [Fatigue, Hunger, Thirst, BloodLoss, Pain], new( "capacity", Stamina, Parameter.Maximum, Operation.Flat, 0 ),
				get => -Math.Min( 65, Math.Floor( get( Fatigue ).Value * 0.4 ) + (get( Hunger ).Value < 25 ? 10 : 0)
					+ (get( Thirst ).Value < 25 ? 10 : 0) + (get( BloodLoss ).Value >= 30 ? 15 : 0) + (get( Pain ).Value >= 50 ? 10 : 0) ) )],
			[new( Transition.Respawning, Stamina, 100 )] );
	}
}
