using System;

namespace Roleplay.Administration;

internal record Penalty( long Account, string Kind, DateTime Until, string Reason );

internal sealed partial class AdminService
{
	internal Action<long, string> Kick;
	internal Func<long, long, bool> Teleport;
	Penalty[] Penalties => state?.Penalties ?? [];
	Penalty[] penaltySource;
	readonly Dictionary<long, List<Penalty>> penaltiesByAccount = new();

	List<Penalty> ForAccount( long account )
	{
		// Moderation replaces the array on commit. Expiry is checked at lookup time.
		var source = Penalties;
		if ( !ReferenceEquals( penaltySource, source ) )
		{
			penaltiesByAccount.Clear();
			foreach ( var penalty in source )
			{
				if ( !penaltiesByAccount.TryGetValue( penalty.Account, out var list ) )
					penaltiesByAccount[penalty.Account] = list = new();
				list.Add( penalty );
			}
			penaltySource = source;
		}
		return penaltiesByAccount.GetValueOrDefault( account );
	}

	internal Penalty Restriction( long account, string kind )
	{
		if ( Penalties.Length == 0 ) return null;
		var penalties = ForAccount( account );
		if ( penalties == null ) return null;
		foreach ( var penalty in penalties )
			if ( penalty.Kind == kind && penalty.Until > DateTime.UtcNow ) return penalty;
		return null;
	}

	Penalty[] ActivePenalties( long account ) =>
		ForAccount( account )?.Where( p => p.Until > DateTime.UtcNow ).ToArray() ?? [];

	void StopWatching( long target )
	{
		foreach ( var observer in sessions.Values.Where( s => s.Watching == target ).ToArray() )
		{
			observer.Watching = 0;
			Refresh?.Invoke( observer.Actor.Account );
		}
	}

	Projection Moderate( Session s, Intent q )
	{
		var actor = s.Actor;
		var id = actor.Account;
		if ( q.Action == "unwatch" )
		{
			if ( s.Watching == 0 ) return View( actor );
			var previous = s.Watching;
			s.Watching = 0;
			Save( state, Entry( "unwatch", id, previous, request: q.Request ) );
			return View( actor, "OK" );
		}
		var target = q.Target;
		if ( !Operator( actor ) || !CanTarget( actor, target, AdminAction.Manage ).Allowed ||
			!CanTarget( actor, target, AdminAction.Read ).Allowed || !ValidReason( q.Reason ) ) return null;
		string op = q.Role;
		bool timed = op is "ban" or "mute" or "jail";
		bool remove = op is "unban" or "unmute" or "unjail";
		if ( !timed && !remove && op is not ("kick" or "goto" or "bring" or "watch") ) return null;
		if ( timed ? q.Minutes is < 1 or > 525600 : q.Minutes != 0 ) return null;
		var current = sessions.GetValueOrDefault( target );
		if ( current == null && !remove && op is not ("ban" or "mute") ) return View( actor, "Offline" );
		if ( (op is "goto" or "bring") && (Active( actor, "fly" ) || Restriction( target, "jail" ) != null) )
			return View( actor, "Blocked" );
		string kind = remove ? op.Substring( 2 ) : op;
		var existing = Restriction( target, kind );
		if ( remove != (existing != null) || state.Accounts[target].Revision != q.Revision ) return View( actor, "Conflict" );
		var payload = $"moderate:{q.Request}:{target}:{current?.Actor.Generation}:{q.Revision}:{existing?.Until.Ticks}:{op}:{q.Minutes}:{q.Reason}";
		if ( q.Action == "preview" )
		{
			s.Pending = payload;
			s.Token = Guid.NewGuid();
			s.Deadline = clock() + 60;
			return View( actor, "ConfirmAction", [Describe( target ), q.Reason], target, q.Revision, token: s.Token );
		}
		if ( q.Confirmation == default || s.Token != q.Confirmation || s.Pending != payload || clock() >= s.Deadline )
			return View( actor, "Stale" );
		s.Pending = null;
		s.Token = default;
		var next = state;
		if ( timed || remove )
		{
			var updated = Penalties.Where( p => p.Until > DateTime.UtcNow && (p.Account != target || p.Kind != kind) ).ToList();
			if ( timed ) updated.Add( new( target, kind, DateTime.UtcNow.AddMinutes( q.Minutes ), q.Reason ) );
			next = state with { Penalties = updated.ToArray() };
		}
		bool moving = op is "goto" or "bring";
		if ( !Save( next, Entry( op, id, target, after: q.Minutes.ToString(), reason: q.Reason,
			outcome: moving ? "Requested" : "OK", request: q.Request ) ) ) return View( actor );
		if ( moving )
		{
			bool moved = Teleport?.Invoke( op == "goto" ? id : target, op == "goto" ? target : id ) == true;
			Save( state, Entry( op, id, target, outcome: moved ? "OK" : "Blocked", request: q.Request ) );
			if ( !moved ) return View( actor, "Blocked" );
		}
		if ( op == "watch" ) s.Watching = target;
		if ( op is "kick" or "ban" )
			Kick?.Invoke( target, op == "kick" ? q.Reason : $"Бан на {q.Minutes} мин. · {q.Reason}" );
		else if ( timed || remove )
			Notify?.Invoke( target, remove ? $"Ограничение снято · {q.Reason}" :
				$"{(op == "jail" ? "Джайл" : "Мут чата и голоса")} на {q.Minutes} мин. · {q.Reason}" );
		return View( actor, "OK" );
	}
}
