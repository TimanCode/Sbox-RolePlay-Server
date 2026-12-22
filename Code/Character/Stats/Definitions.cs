using System;
using System.Collections.Generic;
using System.Linq;

namespace Roleplay;

public enum StatId { Health, Armor, Stamina, Hunger, Thirst, Fatigue, BloodLoss, Pain, Oxygen }
public enum Parameter { Value, Maximum, Regen, Drain }
public enum Operation { Flat, Percent, Multiply, Override }
public enum MaxChange { Clamp, PreserveFraction }
public enum Stacking { Independent, Refresh, Replace, Add, Exclusive, Reject }
public enum Offline { Freeze, Reset, Progress, Rebuild }
public enum Timing { Freeze, WallClock, Drop, Rebuild }
public enum Transition { Alive, Incapacitated, Dead, Respawning }
public enum Outcome { Ok, NotSupported, Invalid, Denied, Conflict, CommitFailed }
public enum ActionKind { Adjust, SetBase, Apply, RemoveEffect, RemoveSource, Upsert, RemoveModifier, Lifecycle, Restore }
public enum ChangeKind { Stat, Parameters, Applied, Removed, Enter, Exit, Lifecycle }
public enum Projection { Owner, Public, Medical, Admin }

public readonly record struct Bounds( double Min, double Max )
{
	internal bool Contains( double x ) => double.IsFinite( x ) && x >= Min && x <= Max;
	internal double Limit( double x ) => Math.Clamp( Profile.Finite( x ), Min, Max );
}
public sealed record Threshold( string Id, double Enter, double Exit, bool Normalized = false, int Priority = 0 );
public sealed record Definition( StatId Id, string Unit, bool HigherIsBetter, Bounds Range, double Base, double Initial,
	MaxChange Resize, Offline Reconnect, Offline Restart, double Regen = 0, double Drain = 0,
	Bounds Rates = default, double Interval = 0, Threshold[] Thresholds = null );
public sealed record Modifier( string Id, StatId Stat, Parameter Target, Operation Op, double Amount, int Priority = 0 );
public sealed record Rule( string Id, StatId[] Inputs, Modifier Output, Func<Func<StatId, StatView>, double> Calculate );
public sealed record Pulse( StatId Stat, double Amount, double Interval );
public sealed record EffectSpec( string Id, int Version, Stacking Policy, double? Duration, Timing Reconnect, Timing Restart,
	Modifier[] Mods, int Cap = 1, string Group = null, int Priority = 0, Pulse Action = null,
	StatId? Condition = null, string RequiredThreshold = null, Transition[] RemoveOn = null, bool BySource = true );
public sealed record ResetRule( Transition On, StatId Stat, double Current );
public readonly record struct StatView( double Base, double Current, double Value, double Maximum, double Regen, double Drain, string State );
public sealed record Command( ActionKind Kind, StatId Stat = default, double Amount = 0, Guid Source = default,
	string Id = null, Modifier Modifier = null, Guid Token = default, Transition Life = default );
public sealed record Request( string Actor, Guid RequestId, Guid Correlation, string Reason, long? Expected = null, bool Admin = false );
public sealed record Receipt( Outcome Status, long Revision, Guid Instance = default, StatView? Before = null, StatView? After = null );
public sealed record StatEvent( Guid Character, long Revision, Guid EventId, Guid Correlation, string Cause,
	ChangeKind Kind, StatId? Stat = null, StatView? Before = null, StatView? After = null,
	Guid Instance = default, Guid Source = default, string Id = null );
public interface IStatsReader
{
	Outcome Read( StatId id, out StatView value );
	IReadOnlyDictionary<StatId, StatView> Snapshot();
}
public interface IStatsCommands
{
	Receipt Apply( Request request, params Command[] commands );
}

public sealed class Profile
{
	public readonly string Id;
	public readonly int Version;
	internal readonly Dictionary<StatId, Definition> Stats = new();
	internal readonly Dictionary<string, EffectSpec> Effects = new();
	internal readonly List<Rule> Rules = new();
	internal readonly List<ResetRule> Resets = new();
	internal readonly List<StatId> Order = new();
	internal readonly Dictionary<StatId, HashSet<StatId>> Parents = new();

	internal static void Require( bool valid )
	{
		if ( !valid ) throw new ArgumentException( "Invalid stats data" );
	}

	internal static double Finite( double value )
	{
		Require( double.IsFinite( value ) );
		return value;
	}

	internal void Validate( Modifier m )
	{
		Require( m != null && !string.IsNullOrWhiteSpace( m.Id ) && Stats.ContainsKey( m.Stat ) &&
			Enum.IsDefined( m.Target ) && Enum.IsDefined( m.Op ) && double.IsFinite( m.Amount ) );
	}

	public Profile( string id, int version, IEnumerable<Definition> definitions, IEnumerable<EffectSpec> effects,
		IEnumerable<Rule> rules = null, IEnumerable<ResetRule> resets = null )
	{
		Require( !string.IsNullOrWhiteSpace( id ) && version > 0 );
		Id = id;
		Version = version;
		foreach ( var d in definitions )
		{
			Require( Enum.IsDefined( d.Id ) && !string.IsNullOrWhiteSpace( d.Unit ) && d.Range.Min < d.Range.Max &&
				double.IsFinite( d.Range.Min ) && double.IsFinite( d.Range.Max ) && d.Range.Contains( d.Base ) &&
				d.Base > d.Range.Min && d.Initial >= d.Range.Min && d.Initial <= d.Base &&
				d.Rates.Min >= 0 && double.IsFinite( d.Rates.Max ) && d.Rates.Contains( d.Regen ) && d.Rates.Contains( d.Drain ) &&
				Finite( d.Interval ) >= 0 && Enum.IsDefined( d.Resize ) && Enum.IsDefined( d.Reconnect ) && Enum.IsDefined( d.Restart ) );
			var thresholds = (d.Thresholds ?? []).OrderByDescending( t => t.Priority ).ThenBy( t => t.Id, StringComparer.Ordinal ).ToArray();
			var ids = new HashSet<string>();
			foreach ( var t in thresholds )
			{
				var range = t.Normalized ? new Bounds( 0, 1 ) : d.Range;
				Require( !string.IsNullOrWhiteSpace( t.Id ) && ids.Add( t.Id ) && range.Contains( t.Enter ) && range.Contains( t.Exit ) && t.Enter != t.Exit );
			}
			Stats.Add( d.Id, d with { Thresholds = thresholds } );
			Parents.Add( d.Id, new() );
		}
		Require( Stats.Count > 0 );
		foreach ( var e in effects )
		{
			Require( !string.IsNullOrWhiteSpace( e.Id ) && e.Version > 0 && Enum.IsDefined( e.Policy ) && e.Mods != null &&
				Enum.IsDefined( e.Reconnect ) && Enum.IsDefined( e.Restart ) && e.Cap > 0 &&
				(e.Duration == null || Finite( e.Duration.Value ) >= 0) &&
				(e.Policy != Stacking.Exclusive || !string.IsNullOrWhiteSpace( e.Group )) &&
				(e.RemoveOn ?? []).All( x => Enum.IsDefined( x ) ) );
			if ( e.Action is Pulse a )
				Require( Stats.ContainsKey( a.Stat ) && double.IsFinite( a.Amount ) && Finite( a.Interval ) >= 0 &&
					(a.Interval == 0) == (e.Duration == 0) );
			Require( e.Duration != 0 || e.Action != null && e.Mods.Length == 0 );
			if ( e.Condition is StatId input )
				Require( Stats.ContainsKey( input ) && Stats[input].Thresholds.Any( t => t.Id == e.RequiredThreshold ) );
			var keys = new HashSet<string>();
			foreach ( var m in e.Mods )
			{
				Validate( m );
				Require( keys.Add( m.Id ) );
				if ( e.Condition.HasValue ) Parents[m.Stat].Add( e.Condition.Value );
			}
			Effects.Add( e.Id, e with { Mods = e.Mods.ToArray(), RemoveOn = (e.RemoveOn ?? []).ToArray() } );
		}
		foreach ( var r in rules ?? [] )
		{
			Validate( r.Output );
			Require( !string.IsNullOrWhiteSpace( r.Id ) && Rules.All( x => x.Id != r.Id ) && r.Calculate != null && r.Inputs.All( Stats.ContainsKey ) );
			Parents[r.Output.Stat].UnionWith( r.Inputs );
			Rules.Add( r with { Inputs = r.Inputs.ToArray() } );
		}
		foreach ( var r in resets ?? [] )
		{
			Require( Stats.ContainsKey( r.Stat ) && Enum.IsDefined( r.On ) && Stats[r.Stat].Range.Contains( r.Current ) &&
				Resets.All( x => x.Stat != r.Stat || x.On != r.On ) );
			Resets.Add( r );
		}
		while ( Order.Count < Stats.Count )
		{
			var ready = Stats.Keys.Where( k => !Order.Contains( k ) && Parents[k].All( Order.Contains ) ).OrderBy( k => k ).ToArray();
			Require( ready.Length > 0 );
			Order.AddRange( ready );
		}
	}
}
