using System;
using System.Collections.Generic;
using System.Linq;
using static Roleplay.Units.Operation;

namespace Roleplay.Units;

internal sealed partial class UnitService
{
	Audit Apply( Snapshot s, Dictionary<Guid, Invitation> pending, Actor actor, Command c )
	{
		var now = DateTime.UtcNow;
		Cargo shipment = null;
		bool elevated = false;
		var who = actor.Character;
		var me = s.Members.GetValueOrDefault( who );
		var unit = me?.Unit;
		var target = c.Target;
		var other = s.Members.GetValueOrDefault( target );
		var result = new Result( "OK" );
		string destination = null, before = null, after = null;
		string Rank( Guid id ) => personnel.Rank( s.Data, id );
		int Order( string rank ) => personnel.Order( rank ) ?? throw new UnitError( "InvalidRank" );
		string Describe( Snapshot data, Guid id )
		{
			var member = data.Members.GetValueOrDefault( id );
			var rank = personnel.Rank( data.Data, id );
			return member == null ? rank : $"{member.Unit.ToUpperInvariant()} · {rank} · {member.Position}";
		}
		void Check( string right ) => Require( Can( s, who, unit, "unit." + right ) );
		void Reason() => Require( !string.IsNullOrWhiteSpace( c.Reason ), "ReasonRequired" );
		void Leader() => Require( me?.Position is Position.Commander or Position.Deputy );
		void Join()
		{
			Require( target != Guid.Empty && !s.Members.ContainsKey( target ), "AlreadyMember" );
			Require( !access.Archived( target ), "NoActiveCharacter" );
			var rank = personnel.EntryRank( s.Data, target, definitions[unit] );
			Require( definitions[unit].Ranks.Contains( rank ), "InvalidRank" );
			personnel.SetRank( s.Data, target, rank );
			s.Members.Add( target, new( unit, now ) );
			foreach ( var i in pending.Values.Where( i => i.To.Character == target ).ToArray() ) pending.Remove( i.Id );
		}
		void Leave()
		{
			Require( s.Members.GetValueOrDefault( target )?.Unit == unit && unit != null, "NotMember" );
			s.Members.Remove( target );
			foreach ( var p in s.Requests.Values.Where( p => p.Character == target && p.Status == "Pending" ).ToArray() )
				s.Requests[p.Id] = p with { Status = "Cancelled" };
		}

		void Dismiss()
		{
			Require( unit != personnel.BaseUnit, "BaseUnitProtected" );
			Leave();
			if ( personnel.BaseUnit is not { } home ) return;
			destination = home;
			personnel.SetRank( s.Data, target, personnel.EntryRank( s.Data, target, definitions[home] ) );
			s.Members.Add( target, new( home, now ) );
		}
		void AuthorizeRank( Guid officer, string scope, string nextRank )
		{
			int old = Order( Rank( target ) ), next = Order( nextRank ), mine = Order( Rank( officer ) );
			Require( officer != target && mine > old && mine > next, "HierarchyDenied" );
			Require( personnel.Officer( Rank( officer ) ) &&
				Can( s, officer, scope, next > old ? "unit.promote" : "unit.demote" ) );
		}

		var admin = c.Action switch
		{
			AssignCommander or RemoveCommander => "commander.manage",
			Enroll or Expel => "membership.manage",
			SetRank => "rank.manage", Adjust => "materials.adjust", AdjustWarehouse => "warehouse.adjust", _ => null
		};
		if ( admin != null )
		{
			Reason();
			Require( access.Administrative( actor, "admin.unit." + admin, c ) );
			unit = c.Unit;
			Require( unit != null && definitions.ContainsKey( unit ), "UnitNotFound" );
			if ( c.Action is not (Enroll or Adjust or AdjustWarehouse) ) Require( other?.Unit == unit, "NotMember" );
		}
		else
		{
			Require( who != Guid.Empty, "NoActiveCharacter" );
			if ( c.Action is not (Accept or Decline or Deposit or Withdraw) ) Require( me != null, "NotMember" );
			if ( c.Action != Transfer ) Require( c.Unit == null );
		}

		switch ( c.Action )
		{
			case WarehouseAccess:
				Require( me.Position == Position.Commander && inventory is InventoryStore );
				Require( definitions[unit].Ranks.Contains( c.Value ) && c.Delta is 0 or 1, "InvalidRank" );
				Require( c.SourceRevision == s.Revision - 1, "Stale" );
				var matrix = s.Units[unit];
				var allowed = ((c.Reason switch
				{
					"craft" => matrix.CraftRanks,
					"crate" => matrix.CrateRanks,
					_ => matrix.WarehouseRanks
				}) ?? []).ToHashSet();
				before = allowed.Contains( c.Value ).ToString();
				if ( c.Delta == 1 ) allowed.Add( c.Value );
				else allowed.Remove( c.Value );
				s.Units[unit] = c.Reason switch
				{
					"craft" => matrix with { CraftRanks = allowed.ToArray() },
					"crate" => matrix with { CrateRanks = allowed.ToArray() },
					_ => matrix with { WarehouseRanks = allowed.ToArray() }
				};
				after = allowed.Contains( c.Value ).ToString();
				break;
			case Invite:
				Check( "invite" );
				Require( !access.Archived( target ), "NoActiveCharacter" );
				var recipient = access.Online( target );
				Require( recipient != null && recipient.Character == target && access.Current( recipient ) && other == null, "InvitationExpired" );
				Require( !pending.Values.Any( i => i.From == actor && i.To == recipient ), "RequestConflict" );
				var invite = new Invitation( Guid.NewGuid(), actor, recipient, unit );
				pending.Add( invite.Id, invite );
				result = new( "OK", invite.Id );
				break;
			case CancelInvite:
			case Accept:
			case Decline:
				Require( pending.Remove( target, out var invitation ), "InvitationExpired" );
				Require( c.Action == CancelInvite ? actor == invitation.From : actor == invitation.To );
				unit = invitation.Unit;
				target = invitation.To.Character;
				if ( c.Action == Accept )
				{
					Require( access.Current( invitation.From ) && Can( s, invitation.From.Character, unit, "unit.invite" ), "InvitationExpired" );
					Join();
				}
				break;
			case Enroll: Join(); break;
			case Expel: Dismiss(); break;
			case Kick:
				Check( "kick" );
				Leader();
				Reason();
				Require( other?.Unit == unit && Order( Rank( who ) ) > Order( Rank( target ) )
					&& (other.Position == Position.None || other.Position == Position.Deputy && me.Position == Position.Commander), "HierarchyDenied" );
				Dismiss();
				break;
			case AssignCommander:
				Require( !s.Members.Values.Any( m => m.Unit == unit && m.Position == Position.Commander ), "PositionOccupied" );
				s.Members[target] = other with { Position = Position.Commander };
				break;
			case RemoveCommander:
				Require( other.Position == Position.Commander );
				s.Members[target] = other with { Position = Position.None };
				break;
			case Deputy:
			case RemoveDeputy:
				Check( "deputy.manage" );
				Require( me.Position == Position.Commander && other?.Unit == unit );
				Require( other.Position == (c.Action == Deputy ? Position.None : Position.Deputy), "PositionOccupied" );
				if ( c.Action == Deputy )
					Require( s.Members.Values.Count( m => m.Unit == unit && m.Position == Position.Deputy ) < definitions[unit].Deputies, "DeputyLimit" );
				s.Members[target] = other with { Position = c.Action == Deputy ? Position.Deputy : Position.None };
				break;
			case Promote:
			case Demote:
			case SetRank:
				Require( other?.Unit == unit && definitions[unit].Ranks.Contains( c.Value ), "InvalidRank" );
				if ( c.Action != SetRank )
				{
					AuthorizeRank( who, unit, c.Value );
					Require( c.Action == Promote ? Order( c.Value ) > Order( Rank( target ) ) :
						Order( c.Value ) < Order( Rank( target ) ), "HierarchyDenied" );
				}
				personnel.SetRank( s.Data, target, c.Value );
				break;
			case Discharge:
			case Transfer:
				Reason();
				target = who;
				if ( c.Action == Transfer )
				{
					Check( "transfer.request" );
					Require( c.Unit != null && definitions.ContainsKey( c.Unit ) && c.Unit != unit, "UnitNotFound" );
					destination = c.Unit;
					Require( c.Value == null || definitions[destination].Ranks.Contains( c.Value ), "InvalidRank" );
				}
				else Require( unit != personnel.BaseUnit, "BaseUnitProtected" );
				Require( !s.Requests.Values.Any( p => p.Character == who && p.Status == "Pending" && p.Destination == destination ), "RequestConflict" );
				var id = Guid.NewGuid();
				s.Requests.Add( id, new( id, who, unit, destination, c.Reason, now, Consent: destination != null,
					RequestedRank: destination == null ? null : c.Value, OriginalRank: Rank( who ) ) );
				result = new( "OK", id );
				break;
			case Approve:
			case Reject:
			case Cancel:
				Require( s.Requests.TryGetValue( target, out var request ) && request.Status == "Pending", "RequestConflict" );
				target = request.Character;
				destination = request.Destination;
				Require( unit == request.Source || unit == destination );
				if ( c.Action == Cancel )
				{
					Require( target == who );
					request = request with { Status = "Cancelled" };
				}
				else
				{
					Leader();
					Check( destination == null ? "discharge.resolve" : "transfer.approve" );
					Require( target != who );
					if ( c.Action == Reject ) request = request with { Status = "Rejected" };
					else if ( destination == null )
					{
						Dismiss();
						request = request with { Status = "Approved" };
					}
					else
					{
						if ( request.RequestedRank != null )
						{
							Require( request.OriginalRank == Rank( target ), "RequestConflict" );
							if ( request.RequestedRank != Rank( target ) ) AuthorizeRank( who, unit, request.RequestedRank );
						}
						request = unit == request.Source ? request with { From = who } : request with { To = who };
						if ( request.From != Guid.Empty && request.To != Guid.Empty && request.Consent )
						{
							bool Approver( Guid a, string scope ) => Can( s, a, scope, "unit.transfer.approve" )
								&& s.Members[a].Position != Position.None;
							Require( Approver( request.From, request.Source ) && Approver( request.To, destination ) );
							var agreed = request.RequestedRank ?? Rank( target );
							Require( definitions[destination].Ranks.Contains( agreed ), "InvalidRank" );
							if ( agreed != Rank( target ) )
							{
								AuthorizeRank( request.From, request.Source, agreed );
								AuthorizeRank( request.To, destination, agreed );
								personnel.SetRank( s.Data, target, agreed );
							}
							unit = request.Source;
							Leave();
							s.Members.Add( target, new( destination, now ) );
							request = request with { Status = "Committed" };
						}
					}
				}
				s.Requests[request.Id] = request;
				after = request.Status;
				break;
			case Adjust:
				Require( inventory is not InventoryStore, "MaterialsDisabled" );
				Require( c.Delta != 0 && Enum.IsDefined( c.Kind ), "InvalidQuantity" );
				before = s.Units[unit].Balance( c.Kind ).ToString();
				s.Units[unit] = s.Units[unit].Change( c.Kind, c.Delta );
				after = s.Units[unit].Balance( c.Kind ).ToString();
				break;
			case AdjustWarehouse:
				Require( inventory != null && !projectionPending, "DependencyUnavailable" );
				var correction = inventory.AdjustWarehouse( s.Data, actor, c, s.Units[unit].Container, definitions[unit].MaxMass );
				Require( correction != null && correction.Item != Guid.Empty && correction.Quantity > 0, "ItemNotFound" );
				before = $"{correction.Source}/{correction}";
				after = $"{correction.Destination}/{correction}";
				result = new( "OK", correction.Item );
				break;
			case Deposit:
			case Withdraw:
			case Credit:
			case Extract:
				Require( inventory != null && !projectionPending, "DependencyUnavailable" );
				var world = inventory.World;
				Require( world != null, "DependencyUnavailable" );
				var binding = world.ResolveTerminal( c.Terminal );
				if ( c.Action is Deposit or Withdraw )
				{
					var right = c.Action == Deposit ? "unit.warehouse.deposit" : "unit.warehouse.withdraw";
					if ( binding?.Unit != unit || !Can( s, who, unit, right ) )
					{
						Require( binding != null && definitions.ContainsKey( binding.Unit ) &&
							access is IWarehouseAccess rights && rights.OverrideWarehouse( actor, true ),
							binding?.Unit != unit ? "InvalidTerminal" : "PermissionDenied" );
						unit = binding.Unit;
						elevated = true;
					}
				}
				else Check( c.Action == Credit ? "materials.deposit" : "materials.withdraw" );
				Require( c.Terminal != Guid.Empty && binding is { Enabled: true } && binding.WorldId == c.Terminal
					&& binding.Unit == unit && (c.Action is Deposit or Withdraw ? binding.Warehouse : binding.Materials), "InvalidTerminal" );
				Require( world.CanInteract( actor, c.Terminal ), "OutOfRange" );
				var stock = s.Units[unit];
				if ( c.Action == Withdraw && c.Value == "hand" && !elevated )
					Require( me.Position == Position.Commander || stock.CrateRanks?.Contains( Rank( who ) ) == true );
				var cargo = c.Action switch
				{
					Credit => inventory.ConsumeCrate( s.Data, actor, target, c.Terminal, c.SourceRevision ),
					Extract => inventory.CreateCrate( s.Data, actor, c.Kind, c.Value, c.Terminal, c.DestinationRevision ),
					_ => inventory.MoveItem( s.Data, actor, c, stock.Container, definitions[unit].MaxMass )
				};
				Require( cargo != null && cargo.Item != Guid.Empty && (c.Action == Extract || cargo.Item == target)
					&& cargo.Quantity > 0 && (cargo.Mass > 0 || inventory is InventoryStore && cargo.Mass == 0), "ItemNotFound" );
				if ( c.Action == Deposit ) Require( cargo.Destination == stock.Container && cargo.Source != stock.Container );
				if ( c.Action == Withdraw ) Require( cargo.Source == stock.Container && cargo.Destination != stock.Container );
				shipment = cargo;
				before = $"{cargo.Source}/{cargo}";
				after = $"{cargo.Destination}/{cargo}";
				if ( c.Action is Credit or Extract )
				{
					Require( cargo.Amount > 0 && Enum.IsDefined( cargo.Kind ) && (c.Action != Extract || cargo.Kind == c.Kind), "InvalidQuantity" );
					s.Units[unit] = stock.Change( cargo.Kind, c.Action == Credit ? cargo.Amount : -cargo.Amount );
					before += "/" + stock.Balance( cargo.Kind );
					after += "/" + s.Units[unit].Balance( cargo.Kind );
				}
				result = new( "OK", cargo.Item );
				target = who;
				break;
			default: throw new UnitError( "PermissionDenied" );
		}
		return new( s.Revision, Guid.NewGuid(), now, actor, c, unit, target,
			before ?? Describe( state, target ), after == null ? Describe( s, target ) :
			before == null ? $"{after}/{Describe( s, target )}" : after, result, destination, shipment, elevated );
	}
}
