using System;

namespace Roleplay.Persistence;

internal interface ICommitStore<T>
{
	T Load();
	void Commit( T value );
	void CommitInventory( T value ) => Commit( value );
}

internal record Envelope( long Sequence, uint Checksum, string Payload );

// Two alternating generations. Never fall back to older privileges after an ambiguous write.
internal sealed class CommitStore<T>( Func<string,string> read, Action<string,string> write,
	Func<T,string> encode, Func<string,T> decode, Func<Envelope,string> wrap, Func<string,Envelope> unwrap,
	Func<string,uint> checksum, bool journal = false ) : ICommitStore<T>
{
	long sequence;
	static string Name( long n ) => $"accounts-{n % 2}.json";

	Envelope Verify( string raw, long slot )
	{
		var item = unwrap( raw );
		if ( item.Sequence < 1 || item.Sequence % 2 != slot || item.Payload == null ||
			checksum( $"{item.Sequence}:{item.Payload}" ) != item.Checksum ) throw new InvalidOperationException();
		return item;
	}

	public T Load()
	{
		// A verified intent becomes binding only once its sequence is published.
		var pending = read( "initialized" );
		if ( journal && pending?.StartsWith( "redo:" ) == true )
		{
			var n = long.Parse( pending.Substring( 5 ) );
			var raw = read( "intent.json" );
			var item = Verify( raw, n % 2 );
			if ( item.Sequence != n || (n > 1 && Verify( read( Name( n - 1 ) ), (n - 1) % 2 ).Sequence != n - 1) )
				throw new InvalidOperationException();
			write( Name( n ), raw );
			if ( Verify( read( Name( n ) ), n % 2 ) != item ) throw new InvalidOperationException();
			write( "initialized", n.ToString() );
		}
		Envelope latest = null;
		for ( int i = 0; i < 2; i++ )
		{
			var raw = read( Name( i ) );
			if ( raw == null ) continue;
			var item = Verify( raw, i );
			if ( latest != null && Math.Abs( item.Sequence - latest.Sequence ) != 1 ) throw new InvalidOperationException();
			if ( latest == null || latest.Sequence < item.Sequence ) latest = item;
		}
		if ( latest == null )
		{
			if ( read( "initialized" ) != null ) throw new InvalidOperationException();
			return default;
		}
		var marker = read( "initialized" );
		if ( marker != latest.Sequence.ToString() )
			throw new InvalidOperationException();
		if ( latest.Sequence > 1 && read( Name( latest.Sequence - 1 ) ) == null ) throw new InvalidOperationException();
		sequence = latest.Sequence;
		return decode( latest.Payload ) ?? throw new InvalidOperationException();
	}

	public void Commit( T value )
	{
		var payload = encode( value );
		var next = checked(sequence + 1);
		var item = new Envelope( next, checksum( $"{next}:{payload}" ), payload );
		var raw = wrap( item );
		if ( journal )
		{
			write( "intent.json", raw );
			var intent = read( "intent.json" );
			if ( intent != raw || Verify( intent, next % 2 ) != item ) throw new InvalidOperationException();
			write( "initialized", $"redo:{next}" );
			if ( read( "initialized" ) != $"redo:{next}" ) throw new InvalidOperationException();
		}
		else write( "initialized", "pending" );
		write( Name( next ), raw );
		var saved = read( Name( next ) );
		// In journal mode the identical envelope already passed decoding and checksum verification.
		if ( journal ? saved != raw : Verify( saved, next % 2 ) != item ) throw new InvalidOperationException();
		write( "initialized", next.ToString() );
		if ( read( "initialized" ) != next.ToString() ) throw new InvalidOperationException();
		sequence = next;
	}
}
