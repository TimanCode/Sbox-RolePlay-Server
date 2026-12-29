using System;
using System.Collections.Generic;
using System.Linq;

namespace Roleplay.Units;

internal record RosterEntry( Guid Character, string Rank, Position Position );
internal record RequestSummary( Guid Id, Guid Character, string Source, string Destination, bool From, bool To, string RequestedRank );
internal record HistoryEntry( long Revision, DateTime At, Operation Action, Guid Character );
internal record InvitationSummary( Guid Id, string Unit, Guid Inviter );
internal record UnitPage( long Revision, string Unit, string Name, RosterEntry[] Members, RequestSummary[] Requests,
	UnitData Materials, Cargo[] Warehouse, HistoryEntry[] History, InvitationSummary[] Invitations );

internal sealed partial class UnitService
{
	readonly Dictionary<Actor, (string Unit, string Right, Action Revoke)> subscriptions = new();
	readonly Dictionary<Actor, Action> pages = new();

	readonly Dictionary<Actor, Action> staffPages = new();

	internal void SubscribeStaff( Actor actor, Action revoke )
	{
		lock ( gate ) staffPages[actor] = revoke;
	}

	public void SubscribePage( Actor actor, Action revoke )
	{
		lock ( gate )
		{
			if ( blocked || !access.Current( actor ) ) revoke();
			else pages[actor] = revoke;
		}
	}

	public bool Subscribe( Actor actor, string permission, Action revoke )
	{
		lock ( gate )
		{
			if ( blocked || !access.Current( actor ) || !state.Members.TryGetValue( actor.Character, out var m )
				|| !Can( state, actor.Character, m.Unit, permission ) ) return false;
			subscriptions[actor] = (m.Unit, permission, revoke);
			return true;
		}
	}

	// Session and policy changes also invoke this outside the command path.
	public void Refresh()
	{
		lock ( gate )
		{
			// Pages combine several permissions. Discard the whole projection on invalidation.
			var stale = pages.Values.Concat( staffPages.Values ).ToArray();
			staffPages.Clear();
			pages.Clear();
			foreach ( var revoke in stale )
				try { revoke(); } catch { }
			foreach ( var i in invites.Values.ToArray() )
			{
				try
				{
					if ( !blocked && access.Current( i.From ) && access.Current( i.To )
						&& Can( state, i.From.Character, i.Unit, "unit.invite" ) ) continue;
				}
				catch { }
				invites.Remove( i.Id );
			}
			foreach ( var (a, sub) in subscriptions.ToArray() )
			{
				try
				{
					if ( !blocked && access.Current( a ) && Can( state, a.Character, sub.Unit, sub.Right ) ) continue;
				}
				catch { }
				subscriptions.Remove( a );
				try { sub.Revoke(); } catch { }
			}
		}
	}

	public UnitPage Page( Actor actor, int offset )
	{
		lock ( gate )
		{
			const int size = 25;
			Require( !blocked && offset >= 0 && access.Current( actor ), "NotAuthenticated" );
			var id = actor.Character;
			var unit = state.Members.GetValueOrDefault( id )?.Unit;
			bool View( string key ) => unit != null && Can( state, id, unit, "unit." + key );
			var invitations = invites.Values.Where( i => i.To == actor && access.Current( i.From )
				&& Can( state, i.From.Character, i.Unit, "unit.invite" ) ).Skip( offset ).Take( size )
				.Select( i => new InvitationSummary( i.Id, i.Unit, i.From.Character ) ).ToArray();
			var roster = View( "roster.view" ) ? state.Members.Where( p => p.Value.Unit == unit ).OrderBy( p => p.Key )
				.Skip( offset ).Take( size ).Select( p => new RosterEntry( p.Key, personnel.Rank( state.Data, p.Key ), p.Value.Position ) ).ToArray() : null;
			var requests = state.Requests.Values.Where( p => p.Status == "Pending" && (p.Character == id ||
				(p.Source == unit || p.Destination != null && p.Destination == unit) &&
				View( p.Destination == null ? "discharge.resolve" : "transfer.approve" )) )
				.Skip( offset ).Take( size ).Select( p => new RequestSummary( p.Id, p.Character, p.Source, p.Destination,
					p.From != Guid.Empty, p.To != Guid.Empty, p.RequestedRank ) ).ToArray();
			var history = View( "history.view" ) ? state.History.AsEnumerable().Reverse().Where( e => e.Scope == unit )
				.Skip( offset ).Take( size ).Select( e => new HistoryEntry( e.Revision, e.Utc, e.Command.Action, e.Subject ) ).ToArray() : null;
			var stock = unit == null ? null : state.Units[unit];
			return new( state.Revision, unit, unit == null ? null : definitions[unit].Name, roster, requests,
				inventory is not InventoryStore && View( "materials.view" ) ? stock with { Container = Guid.Empty } : null,
				View( "warehouse.view" ) ? inventory?.Page( state.Data, actor, stock.Container, offset, size ) : null,
				history, invitations );
		}
	}
}
