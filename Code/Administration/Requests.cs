using System;

namespace Roleplay.Administration;

internal sealed partial class AdminService
{
	internal Func<long, string> CharacterLabel;
	internal Func<string, long> ResolveNumber;
	string Label( long account ) => CharacterLabel?.Invoke( account ) ?? "Без персонажа";

	internal Projection View( CommandContext actor, string status = "Ready", string[] rows = null,
		long target = 0, long revision = 0, string[] choices = null, Guid token = default, Guid correlation = default )
	{
		var id = actor.Account;
		return new( actor.Generation, GetRole( id )?.ToString() ?? "", IsOnAdminDuty( id ),
			Evaluate( actor, AdminAction.Duty ).Allowed, Evaluate( actor, AdminAction.Read ).Allowed,
			Evaluate( actor, AdminAction.History ).Allowed, policy.Version, Ready ? status : "Maintenance",
			rows ?? [], target, revision, choices ?? [], token, correlation, Modes: Operator( actor ) ? sessions[id].Modes.ToArray() : null,
			Watching: Operator( actor ) ? sessions[id].Watching : 0,
			OpenCount: Tickets.Count( t => t.Answer == null && (Operator( actor ) || t.Author == id) ) );
	}

	internal bool Admit( CommandContext actor )
	{
		if ( actor == null || !sessions.TryGetValue( actor.Account, out var s ) || s.Actor != actor ) return false;
		var now = clock();
		if ( now - s.Window >= 1 ) { s.Window = now; s.Count = 0; s.DenialLogged = false; }
		if ( ++s.Count <= 5 ) return true;
		LimitedRequests++;
		return false;
	}

	// All entry points execute synchronously on the dedicated simulation thread.
	internal Projection Handle( CommandContext actor, Intent q )
	{
		if ( actor == null || !sessions.TryGetValue( actor.Account, out var s ) || s.Actor != actor ) return null;
		if ( !Ready ) return View( actor );
		var id = actor.Account;
		Projection Fail( string code )
		{
			DeniedRequests++;
			s.Pending = null;
			s.Subscribed = false;
			if ( q?.Action is not ("own" or "close") && !s.DenialLogged )
			{
				s.DenialLogged = true;
				Save( state, Entry( q?.Action is "prepare" or "set" or "on" or "history" or "list" or "players" or "get" or "mode" or "queue" or "report" or "answer" or "claim" or "preview" or "execute" or "unwatch" ? q.Action : "invalid",
					id, q?.Target ?? 0, outcome: code, request: q?.Request ?? default ) );
			}
			return View( actor, code );
		}
		if ( q == null || q.Request == default || q.Generation != actor.Generation || q.Page is < 0 or > 10000000 ||
			q.Role == null || q.Role.Length > 16 || q.Reason == null || q.Reason.Length > 200 ) return Fail( "Stale" );
		if ( q.Action is "get" or "history" && !string.IsNullOrEmpty( q.Number ) )
		{
			var resolved = q.Number.Length == 10 ? ResolveNumber?.Invoke( q.Number ) ?? 0 : 0;
			if ( resolved <= 0 ) return Fail( "Denied" );
			q = q with { Target = resolved };
		}
		if ( q.Action is "preview" or "execute" or "unwatch" )
			return Moderate( s, q ) ?? Fail( "Denied" );
		if ( q.Action is "mode" or "queue" or "mine" or "report" or "answer" or "claim" )
			return Support( s, q ) ?? Fail( "Denied" );
		if ( q.Action == "own" ) return View( actor );
		if ( q.Action == "close" )
		{
			s.Subscribed = false;
			s.Pending = null;
			return View( actor );
		}
		if ( q.Action is "on" or "off" )
		{
			if ( q.Action == "on" && !Evaluate( actor, AdminAction.Duty ).Allowed ) return Fail( "Denied" );
			return View( actor, SetDuty( s, q.Action == "on", "manual", q.Request ) );
		}
		if ( q.Action == "players" )
		{
			if ( !Evaluate( actor, AdminAction.Read ).Allowed ) return Fail( "Denied" );
			s.Subscribed = true;
			var online = sessions.Keys.OrderBy( x => x ).Skip( q.Page * 10 ).Take( 11 ).ToArray();
			return View( actor ) with
			{
				Players = online.Take( 10 ).Select( x => new OnlinePlayer( x, sessions[x].Name,
					x == id || CanTarget( actor, x, AdminAction.Read ).Allowed, Label( x ) ) ).ToArray(),
				MorePlayers = online.Length > 10
			};
		}
		if ( q.Action == "get" && q.Target == id && Evaluate( actor, AdminAction.Read ).Allowed )
			return View( actor, rows: [Describe( id ), string.Join( ", ", policy.Permissions( GetRole( id ).Value ) )], target: id );
		if ( q.Action == "list" && Evaluate( actor, AdminAction.Read ).Allowed )
		{
			s.Subscribed = true;
			var rows = state.Accounts.Keys.Where( x => x == id || (IsAdmin( x ) && CanTarget( actor, x, AdminAction.Read ).Allowed) )
				.OrderByDescending( x => x == id ).ThenBy( x => x ).Skip( q.Page * 10 ).Take( 10 )
				.Select( x => x == id ? $"Вы · {Describe( x )}" : Describe( x ) ).ToArray();
			return View( actor, rows: rows );
		}
		var target = q.Target;
		if ( q.Action == "history" && CanTarget( actor, target, AdminAction.History ).Allowed )
		{
			if ( !Save( state, Entry( "history", id, target, request: q.Request ) ) ) return View( actor );
			s.Subscribed = true;
			var rows = state.History.AsEnumerable().Reverse().Where( x => x.Target == target && x.Action is "role" or "chief" )
				.Skip( q.Page * 10 ).Take( 10 ).Select( x => $"{x.Utc:u} {x.Before} → {x.After} · {x.Reason}" ).ToArray();
			return View( actor, rows: rows, target: target );
		}
		if ( !CanTarget( actor, target, AdminAction.Read ).Allowed ) return Fail( "Denied" );
		var account = state.Accounts[target];
		var manage = CanTarget( actor, target, AdminAction.Manage ).Allowed;
		if ( q.Action == "get" )
		{
			s.Subscribed = true;
			var choices = Policy.Order.Where( r => manage && r < GetRole( id ) && r != GetRole( target ) )
				.Select( r => r.ToString() ).ToArray();
			return View( actor, "Ready", [Describe( target ), string.Join( ", ", policy.Permissions( GetRole( target ).Value ) )],
				target, account.Revision, choices ) with
			{
				Online = sessions.ContainsKey( target ),
				Restrictions = Operator( actor ) && manage ? Penalties.Where( p => p.Account == target && p.Until > DateTime.UtcNow ).ToArray() : null
			};
		}
		if ( !manage || q.Action is not ("prepare" or "set") || !ValidReason( q.Reason ) ||
			Parse( q.Role ) is not { } role || role >= GetRole( id ) ) return Fail( "Denied" );
		var key = $"{id}:role:{q.Request}";
		var payload = $"{target}:{q.Revision}:{role}:{q.Reason}";
		if ( q.Action == "set" && state.Results.TryGetValue( key, out var previous ) )
			return previous.Payload == payload ? View( actor, "OK", target: target, revision: previous.Revision,
				correlation: previous.Correlation ) : Fail( "Conflict" );
		if ( account.Revision != q.Revision || account.Role == q.Role ) return Fail( "Conflict" );
		if ( q.Action == "prepare" )
		{
			s.Pending = payload;
			s.Token = Guid.NewGuid();
			s.Deadline = clock() + 60;
			return View( actor, "Confirm", [$"{Label( target )} · {account.Role} → {role}", q.Reason], target, account.Revision, token: s.Token );
		}
		if ( q.Confirmation == default || s.Token != q.Confirmation || s.Pending != payload || clock() >= s.Deadline )
			return Fail( "Stale" );
		s.Pending = null;
		var result = Change( id, target, role, q.Reason, q.Request, key, payload );
		return View( actor, result.Status, target: target, revision: state.Accounts[target].Revision, correlation: result.Correlation );
	}

	string Describe( long id ) => $"{Label( id )} · {GetRole( id )} · {(sessions.ContainsKey( id ) ? "online" : "offline")}";
}
