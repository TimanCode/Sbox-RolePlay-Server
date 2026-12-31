using System;

namespace Roleplay.Administration;

internal record Ticket( long Number, long Author, string Name, string Message, DateTime Created,
	long Handler = 0, string Answer = null, string AuthorNumber = "" );

internal sealed partial class AdminService
{
	Ticket[] Tickets => state.Tickets ?? [];

	internal event Action<long, string> Notify;

	bool Operator( CommandContext actor ) => actor != null && GetRole( actor.Account ) == AdminRole.Chief &&
		Evaluate( actor, AdminAction.Duty ).Allowed && IsOnAdminDuty( actor.Account );

	internal bool Active( CommandContext actor, string mode ) =>
		Operator( actor ) && sessions[actor.Account].Modes.Contains( mode );

	internal void MovementModes( CommandContext actor, out bool hide, out bool fly )
	{
		hide = fly = false;
		if ( !Operator( actor ) ) return;
		var modes = sessions[actor.Account].Modes;
		hide = modes.Contains( "hide" );
		fly = modes.Contains( "fly" );
	}

	Projection Support( Session session, Intent q )
	{
		var actor = session.Actor;
		var id = actor.Account;
		var queue = q.Action is "queue" or "claim" or "answer";
		if ( queue && !Operator( actor ) ) return null;
		if ( q.Action == "mode" )
		{
			if ( !Operator( actor ) || q.Role is not ("fly" or "god" or "hide" or "esp") || q.Target is not (0 or 1) ) return null;
			bool enable = q.Target == 1;
			if ( session.Modes.Contains( q.Role ) != enable )
			{
				if ( !Save( state, Entry( "mode", id, id, after: enable ? "On" : "Off", reason: q.Role, request: q.Request ) ) )
					return View( actor );
				if ( enable ) session.Modes.Add( q.Role );
				else session.Modes.Remove( q.Role );
			}
			return View( actor, "OK" );
		}

		string status = "Ready";
		if ( q.Action == "report" )
		{
			if ( !ValidReason( q.Reason ) ) return null;
			var last = Tickets.LastOrDefault( t => t.Author == id );
			if ( last is { Answer: null } ) status = "AlreadyOpen";
			else if ( last != null && (DateTime.UtcNow - last.Created).TotalSeconds < 30 ) status = "Cooldown";
			else
			{
				var ticket = new Ticket( Tickets.LongLength + 1, id, session.Name, q.Reason.Trim(), DateTime.UtcNow );
				if ( !Save( state with { Tickets = [..Tickets, ticket] },
					Entry( "report", id, ticket.Number, request: q.Request ) ) ) return View( actor );
				status = "Sent";
				foreach ( var recipient in sessions.Values.Where( x => Operator( x.Actor ) ) )
					Notify?.Invoke( recipient.Actor.Account, $"Новый репорт #{ticket.Number} · F7 → Очередь" );
			}
		}
		if ( q.Action is "claim" or "answer" )
		{
			if ( q.Target <= 0 || q.Target > Tickets.Length ) return null;
			var ticket = Tickets[q.Target - 1];
			if ( ticket.Answer != null || ticket.Handler != 0 && ticket.Handler != id &&
				sessions.TryGetValue( ticket.Handler, out var owner ) && Operator( owner.Actor ) ) return View( actor, "Conflict" );
			bool answer = q.Action == "answer";
			if ( answer && (ticket.Handler != id || !ValidReason( q.Reason )) ) return null;
			var next = Tickets.ToArray();
			next[q.Target - 1] = ticket with { Handler = id, Answer = answer ? q.Reason.Trim() : null };
			if ( !Save( state with { Tickets = next }, Entry( q.Action, id, ticket.Author,
				reason: ticket.Number.ToString(), request: q.Request ) ) ) return View( actor );
			status = answer ? "Answered" : "OK";
			Notify?.Invoke( ticket.Author, answer ? $"Ответ на репорт #{ticket.Number} · F7 → Мои репорты" : $"Репорт #{ticket.Number} взят в работу" );
		}
		var rows = Tickets.Reverse().Where( t => queue ? t.Answer == null : t.Author == id )
			.Skip( q.Page * 10 ).Take( 11 ).ToArray();
		return View( actor, status ) with { Queue = queue, TicketPage = q.Page, MoreTickets = rows.Length > 10,
			Tickets = rows.Take( 10 ).Select( t => queue ? t with { AuthorNumber = Label( t.Author ) } : t with { Handler = t.Handler == 0 ? 0 : -1 } ).ToArray() };
	}
}
