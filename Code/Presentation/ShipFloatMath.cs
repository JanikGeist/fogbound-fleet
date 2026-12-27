#nullable enable

using System;

namespace Schiffe.Presentation;

/// <summary>
/// The float's pose maths (<see cref="ShipFloat"/>), engine-free: a least-squares plane through the water at stations along both sides
/// of the hull, and the deck clearance that keeps the water below the deck edge in a rough sea. Station <c>i</c>, side <c>s</c>
/// (0 port, 1 starboard) is element <c>2 i + s</c> of a height span. Ship space: +x bow, +y port, heights above the waterline.
/// </summary>
public static class ShipFloatMath
{
	/// <summary>Stations along each side, stern to bow.</summary>
	public const int Stations = 9;

	/// <summary>How much of the water's cross slope the ship rolls with (a ship rolls less than the water surface tilts).</summary>
	public const float RollFollow = 0.6f;

	/// <summary>Pose relative to the anchor: heave (world units), pitch (degrees, nose down positive) and roll (degrees, port up positive).</summary>
	public readonly record struct Pose( float Heave, float Pitch, float Roll )
	{
		/// <summary>Interpolates two poses.</summary>
		public static Pose Lerp( Pose a, Pose b, float t ) =>
			new( a.Heave + ((b.Heave - a.Heave) * t), a.Pitch + ((b.Pitch - a.Pitch) * t), a.Roll + ((b.Roll - a.Roll) * t) );
	}

	/// <summary>Distance of station <paramref name="i"/> from amidships along the hull (bow positive).</summary>
	public static float StationX( int i, float length ) => (0.04f + (0.92f * i / (Stations - 1)) - 0.5f) * length;

	/// <summary>Distance of a side's stations from the centreline (port positive).</summary>
	public static float StationY( int side, float beam ) => (side == 0 ? 0.45f : -0.45f) * beam;

	/// <summary>
	/// The plane through the water heights at the stations (least squares): the mean is the heave, the slope along the hull the
	/// pitch, the slope across it the roll (× <see cref="RollFollow"/>). A long hull averages out the waves shorter than itself.
	/// </summary>
	public static Pose Fit( ReadOnlySpan<float> heights, float length, float beam )
	{
		float sum = 0f, sumX = 0f, sumY = 0f, xx = 0f, yy = 0f;
		for ( var i = 0; i < Stations; i++ )
		{
			var x = StationX( i, length );
			for ( var s = 0; s < 2; s++ )
			{
				var y = StationY( s, beam );
				var h = heights[(2 * i) + s];
				sum += h;
				sumX += h * x;
				sumY += h * y;
				xx += x * x;
				yy += y * y;
			}
		}

		var slopeX = sumX / MathF.Max( xx, 1f );
		var slopeY = sumY / MathF.Max( yy, 1f );
		return new Pose( sum / (2 * Stations), -Degrees( MathF.Atan( slopeX ) ), Degrees( MathF.Atan( slopeY ) ) * RollFollow );
	}

	/// <summary>
	/// The smallest change of heave, pitch and roll that keeps the water at every station below <paramref name="limit"/> (station
	/// <c>i</c>'s allowed water height above the waterline, the same on both sides): the ship rides up a crest, lifts its bow into a
	/// swell and leans away from a sea on its beam instead of letting the wave across the deck. Cyclic projection onto the stations'
	/// half-spaces in (heave, bow rise, side rise); rolling counts as a quarter of the cost of heave or pitch, so a sea on the beam
	/// rolls the ship rather than lifting all of it.
	/// </summary>
	public static Pose Clear( Pose pose, ReadOnlySpan<float> heights, ReadOnlySpan<float> limit, float length, float beam )
	{
		var halfLength = length * 0.5f;
		var halfBeam = beam * 0.5f;
		var z = pose.Heave;
		var bow = halfLength * MathF.Tan( Radians( -pose.Pitch ) );
		var side = halfBeam * MathF.Tan( Radians( pose.Roll ) );
		var moved = false;
		for ( var sweep = 0; sweep < 6; sweep++ )
		{
			var any = false;
			for ( var i = 0; i < Stations; i++ )
			{
				var a = StationX( i, length ) / halfLength;
				for ( var s = 0; s < 2; s++ )
				{
					var b = StationY( s, beam ) / halfBeam;
					var excess = heights[(2 * i) + s] - limit[i] - (z + (a * bow) + (b * side));
					if ( excess <= 0.01f )
					{
						continue;
					}

					var norm = 1f + (a * a) + (4f * b * b);
					z += excess / norm;
					bow += excess * a / norm;
					side += excess * 4f * b / norm;
					any = true;
				}
			}

			if ( !any )
			{
				break;
			}

			moved = true;
		}

		return moved ? new Pose( z, -Degrees( MathF.Atan( bow / halfLength ) ), Degrees( MathF.Atan( side / halfBeam ) ) ) : pose;
	}

	private static float Degrees( float radians ) => radians * (180f / MathF.PI);

	private static float Radians( float degrees ) => degrees * (MathF.PI / 180f);
}
