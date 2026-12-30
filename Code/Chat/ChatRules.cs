using System;
using System.Collections.Generic;
using System.Linq;

namespace Roleplay;

internal sealed record ChatCommand( string Name, string Help, float Range, bool Action = false, bool Ooc = false )
{
	public const int MaxLength = 255;
	public static readonly ChatCommand Speech = new( "", "", 15 );
	static readonly Dictionary<string, string> Aliases = new( StringComparer.OrdinalIgnoreCase );
	public static readonly ChatCommand[] Commands =
	[
		new( "/me", "Действие персонажа", 15, Action: true ),
		new( "/do", "Описание ситуации", 15, Action: true ),
		new( "/try", "Попытка с шансом 50%", 15, Action: true ),
		new( "/w", "Шёпот · 3 м", 3 ),
		new( "/y", "Крик · 40 м", 40 ),
		new( "/looc", "Вне роли · 15 м", 15, Ooc: true ),
		new( "/ooc", "Вне роли · весь сервер", float.PositiveInfinity, Ooc: true )
	];

	public bool Overhead => Name is "/me" or "/do";

	public bool Reaches( float meters, bool blocked ) =>
		meters <= Range && (!blocked || Ooc || !Action && meters <= Range / 2);

	public static ChatCommand Parse( string raw, out string body )
	{
		body = "";
		if ( string.IsNullOrWhiteSpace( raw ) || raw.Length > MaxLength || raw.Any( char.IsControl ) ) return null;
		body = raw.Trim();
		var parts = body.Split( ' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
		if ( !Aliases.TryGetValue( parts[0], out var name ) )
		{
			if ( !body.StartsWith( '/' ) ) return Speech;
			name = parts[0];
		}
		if ( parts.Length != 2 ) return null;
		body = parts[1];
		var command = Commands.FirstOrDefault( c => c.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) );
		if ( command?.Name == "/me" )
		{
			body = body.TrimEnd( ' ', '.', '!', '?', '…', ',', ':', ';' );
			if ( body.Length == 0 ) return null;
			body = body.Any( char.IsLower )
				? char.ToLowerInvariant( body[0] ) + body[1..]
				: body.ToLowerInvariant();
		}
		else if ( command?.Name == "/do" )
		{
			body = body.ToLowerInvariant();
			int first = Array.FindIndex( body.ToCharArray(), char.IsLetter );
			if ( first >= 0 ) body = body[..first] + char.ToUpperInvariant( body[first] ) + body[(first + 1)..];
			if ( !char.IsPunctuation( body[^1] ) ) body += ".";
		}
		return command;
	}
}

internal sealed class ChatLimit
{
	readonly Queue<double> sent = new();
	public bool Allow( double now )
	{
		while ( sent.Count > 0 && now - sent.Peek() >= 5 ) sent.Dequeue();
		if ( sent.Count >= 5 ) return false;
		sent.Enqueue( now );
		return true;
	}
}
