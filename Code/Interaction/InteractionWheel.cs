using Sandbox;
using Sandbox.UI;

namespace Roleplay;

public class InteractionWheel : Panel
{
	public InteractionEntry[] Entries { get; set; }
	public int Selected { get; set; } = -1;

	public override void OnDraw( Painter painter )
	{
		if ( Entries == null || Entries.Length == 0 ) return;
		var center = Box.Rect.Size * .5f;
		float scale = center.x / 280f;
		float step = 360f / Entries.Length;
		float gap = Entries.Length == 1 ? 0f : 1.4f;
		for ( int i = 0; i < Entries.Length; i++ )
		{
			float start = -90f + (i - .5f) * step + gap * .5f;
			bool selected = i == Selected;
			var edge = selected ? new Color( .396f, .812f, 1f ) : new Color( .51f, .56f, .58f );
			painter.Fill = edge;
			painter.Ring( center, 102f * scale, 268f * scale, start, step - gap );

			float inset = selected ? 2f : 1f;
			float angleInset = gap == 0 ? 0 : inset * .32f;
			painter.Fill = selected ? new Color( .141f, .231f, .294f ) : new Color( .09f, .105f, .12f );
			painter.Ring( center, (102f + inset) * scale, (268f - inset) * scale,
				start + angleInset, step - gap - 2f * angleInset );
		}
	}
}
