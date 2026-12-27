using Sandbox.Audio;
using Schiffe.Core.Settings;

namespace Schiffe.Presentation;

/// <summary>
/// The Reduced dynamic range (GDD §11): a downward compressor with make-up gain on the master bus, tuned in
/// <see cref="AudioAccessibility.CompressorGain"/>. Loud events (guns, sinking, thunder) get quieter, quiet ones (sea, creaks) louder.
/// The engine only lets a processor see one channel at a time, so each channel follows its own level.
/// </summary>
public sealed class NightCompressor : AudioProcessor
{
	/// <summary>The range the compressor follows.</summary>
	public DynamicRange Range { get; set; } = DynamicRange.Reduced;

	private readonly float[] _gain = { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f };

	protected override void ProcessSingleChannel( AudioChannel channel, Span<float> input )
	{
		var c = Math.Clamp( channel.Get(), 0, _gain.Length - 1 );
		var peak = 0f;
		for ( var i = 0; i < input.Length; i++ )
		{
			peak = MathF.Max( peak, MathF.Abs( input[i] ) );
		}

		var from = _gain[c];
		var to = AudioAccessibility.Smooth( from, AudioAccessibility.CompressorGain( Range, peak ), input.Length / 48000f );
		_gain[c] = to;
		for ( var i = 0; i < input.Length; i++ )
		{
			input[i] *= from + (to - from) * (i / (float)input.Length);
		}
	}
}
