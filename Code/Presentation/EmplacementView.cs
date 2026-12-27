using Schiffe.Core.Orders;
using Schiffe.UI;

namespace Schiffe.Presentation;

/// <summary>
/// An emplacement on its cell: its model (tools/blender/emplacements.py), bigger than life so it reads from the tactical camera, with its name
/// above it (a question mark over a tarpaulin while the enemy's kind is not known) and the turns until it is ready again.
/// </summary>
public sealed class EmplacementView : Component
{
	// The paint is baked in full colour, darker than a plain tint expects.
	private const float GhostGain = 2.2f;

	private Color? _tint;
	private TextRenderer _label;

	/// <summary>What is shown.</summary>
	public ShownEmplacement State { get; private set; }

	/// <summary>
	/// Builds one on the ground at <paramref name="at"/>, facing <paramref name="yaw"/> (degrees); <paramref name="tint"/> paints all of it (the
	/// placement ghost).
	/// </summary>
	public static EmplacementView Create( GameObject parent, Vector3 at, float yaw, ShownEmplacement state, Color? tint )
	{
		var go = new GameObject( true, $"Emplacement {state.Kind?.ToString() ?? "?"} {state.Cell}" );
		go.Parent = parent;
		go.WorldPosition = at;
		var view = go.AddComponent<EmplacementView>();
		view.State = state;
		view._tint = tint;
		view.Build( yaw );
		return view;
	}

	/// <summary>The mark of a shell that found nothing on an island: a crater.</summary>
	public static GameObject Crater( GameObject parent, Vector3 at, string name )
	{
		var go = new GameObject( true, name );
		go.Parent = parent;
		go.WorldPosition = at;
		var body = Body( go, "crater", (at.x * 0.13f) + (at.y * 0.07f) ); // turned per cell, so that several don't look stamped
		body.Tint = new Color( 1.7f, 1.7f, 1.7f ); // the rim has to show from the tactical camera
		return go;
	}

	private static ModelRenderer Body( GameObject parent, string model, float yaw )
	{
		var go = new GameObject( true, "Model" );
		go.Parent = parent;
		go.LocalRotation = Rotation.FromYaw( yaw );
		var r = go.AddComponent<ModelRenderer>();
		r.Model = Model.Load( $"models/emplacements/{model}.vmdl" );
		return r;
	}

	private static string ModelOf( ShownEmplacement state ) => state switch
	{
		{ Kind: EmplacementKind.Mine, Destroyed: true } => "mine_wreck",
		{ Destroyed: true } => "wreck",
		{ Kind: { } kind } => kind.ToString().ToLowerInvariant(),
		_ => "unknown",
	};

	private void Build( float yaw )
	{
		var body = Body( GameObject, ModelOf( State ), yaw );
		if ( _tint is { } c )
		{
			body.Tint = new Color( c.r * GhostGain, c.g * GhostGain, c.b * GhostGain, 1f );
		}
		else if ( State.Kind == EmplacementKind.Mine )
		{
			var rider = body.GameObject.AddComponent<WaveRider>(); // floats, while its label stays put
			rider.Anchor = WorldPosition - new Vector3( 0, 0, 50f ); // deep enough that no trough bares its underside
			rider.Wobble = 5f;
		}

		var go = new GameObject( true, "Label" ) { Parent = GameObject };
		go.LocalPosition = new Vector3( 0, 0, 1250 );
		_label = go.AddComponent<TextRenderer>();
		_label.FontSize = 64;
		_label.FontWeight = 800;
		_label.Billboard = TextRenderer.BillboardMode.Always;
		_label.HorizontalAlignment = TextRenderer.HAlignment.Center;
		_label.Scale = State.Kind is null ? 10f : 6f;
		_label.Color = State.Destroyed ? new Color( 1.2f, 1.2f, 1.2f ) : State.Reload > 0 ? new Color( 2.2f, 1.6f, 0.65f ) : new Color( 3f, 3f, 3f );
		var name = State.Kind is { } kind ? NameOf( kind ) : "?";
		_label.Text = State.Destroyed ? $"× {name}" : State.Reload > 0 ? $"{name} ({State.Reload})" : name;
	}

	/// <summary>The localized name of a kind.</summary>
	public static string NameOf( EmplacementKind kind ) => Loc.T( $"emplacement.{kind.ToString().ToLowerInvariant()}.name" );
}
