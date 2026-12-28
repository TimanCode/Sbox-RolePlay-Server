// Run from the project with sbox-cli --call run_csharp using this file's absolute path.
// Compile and deserialize every source independently of the editor's hotload cache.
var anchor = Editor.AssetSystem.FindByPath( "models/legion501/l501_chest.clothing" );
var root = System.IO.Path.GetFullPath( System.IO.Path.Combine( anchor.AbsolutePath, "../../.." ) );
var errors = new List<string>();
var catalog = new List<Clothing>();
var paths = System.IO.Directory.GetFiles( root, "*.clothing", System.IO.SearchOption.AllDirectories );
var human = Model.Load( "models/citizen_human/human.vmdl" );
var bones = human.Bones.AllBones.Select( b => b.Name ).ToHashSet();
int compiled = 0;
foreach ( var file in paths )
{
	cancellationToken.ThrowIfCancellationRequested();
	var path = System.IO.Path.GetRelativePath( root, file ).Replace( '\\', '/' );
	var asset = Editor.AssetSystem.FindByPath( path );
	if ( asset == null || !asset.Compile( true ) || asset.IsCompileFailed )
	{
		errors.Add( $"Compilation failed: {path}" );
		continue;
	}
	compiled++;
	// Yield to a new engine frame. Task.Yield can resume in the same editor tick.
	if ( compiled % 10 == 0 ) await Task.Delay( 16, cancellationToken );
	var source = new Clothing();
	source.LoadFromJson( System.IO.File.ReadAllText( file ) );
	var c = asset.LoadResource<Clothing>();
	var sameDir = System.IO.Path.GetDirectoryName( path )?.Replace( '\\', '/' ) ==
		System.IO.Path.GetDirectoryName( c?.Model ?? "" )?.Replace( '\\', '/' );
	if ( c == null || c.IsError || c.ResourcePath != path || c.Model != source.Model ||
		!sameDir || !c.Model.EndsWith( ".vmdl" ) || c.HumanAltModel != c.Model ||
		(c.MaterialGroup ?? "") != (source.MaterialGroup ?? "") ||
		c.Type != Clothing.ClothingType.Clothing || c.Category != source.Category ||
		c.Category == Clothing.ClothingCategory.None || c.Tags != source.Tags ||
		c.SlotsUnder != source.SlotsUnder || c.SlotsOver != source.SlotsOver || c.HideBody != source.HideBody ||
		c.DeformationMode != SkinnedModelRenderer.DeformationModeType.None ||
		c.Title != source.Title || c.Subtitle != source.Subtitle || c.Tags?.StartsWith( "clone,slot:" ) != true )
	{
		errors.Add( $"Invalid native clothing: {path}" );
		continue;
	}
	var model = Model.Load( c.Model );
	if ( model == null || model.IsError || !model.Bones.AllBones.Any( b => bones.Contains( b.Name ) ) )
		errors.Add( $"No Human-compatible model: {path}" );
	if ( !string.IsNullOrEmpty( c.MaterialGroup ) &&
		!System.IO.File.ReadAllText( System.IO.Path.Combine( root, c.Model ) ).Contains( $"name = \"{c.MaterialGroup}\"" ) )
		errors.Add( $"Missing MaterialGroup '{c.MaterialGroup}' in {c.Model} for {path}" );
	catalog.Add( c );
}
int pairs = 0;
var stack = new ClothingContainer();
foreach ( var a in catalog )
{
	if ( a.SlotsOver == 0 && a.SlotsUnder == 0 ) stack.Add( a );
	foreach ( var b in catalog )
	{
		if ( string.CompareOrdinal( a.ResourcePath, b.ResourcePath ) >= 0 ) continue;
		var compatible = (a.SlotsUnder & b.SlotsUnder) == 0 && (a.SlotsOver & b.SlotsOver) == 0;
		if ( a.CanBeWornWith( b ) != compatible || b.CanBeWornWith( a ) != compatible )
			errors.Add( $"Conflict mismatch: {a.ResourceName}, {b.ResourceName}" );
		pairs++;
	}
}
var core = new[] { "l501_helmet", "rex_chest", "standard_legs", "clone_undersuit_chest", "clone_undersuit_legs" };
foreach ( var id in core ) stack.Add( catalog.Single( c => c.ResourceName == id ) );
stack.Normalize();
foreach ( var c in catalog.Where( c => core.Contains( c.ResourceName ) || (c.SlotsUnder == 0 && c.SlotsOver == 0) ) )
	if ( !stack.Has( c ) ) errors.Add( $"Container removed {c.ResourceName}" );
return new { sources = paths.Length, compiled, loaded = catalog.Count, pairs, stacked = stack.Clothing.Count,
	errorCount = errors.Count, failures = errors.Take( 20 ).ToArray() };
