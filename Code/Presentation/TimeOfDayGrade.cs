using Schiffe.Data;

namespace Schiffe.Presentation;

/// <summary>
/// The time-of-day screen grade (ADR-0009 follow-up, match conditions): colour temperature, saturation, contrast, a soft vignette and
/// a bloom boost on the camera's post-process stack (<see cref="ColorGrading"/>, <see cref="ColorAdjustments"/>, <see cref="Vignette"/>,
/// the scene's <see cref="Bloom"/>), driven by the <see cref="TimeOfDayResource"/> of the <see cref="ConditionsDirector"/> and blended
/// like it. Light and sky already carry the tint; this is what makes golden hour read from the tactical camera, where the water body
/// itself stays blue (the engine's water has no tint property). It stays mild on purpose: the grid has to stay readable.
/// Presentation only.
/// </summary>
public sealed class TimeOfDayGrade : Component
{
	/// <summary>Seconds a change of preset takes to blend (the conditions blend takes the same).</summary>
	[Property, Range( 0, 30, false )] public float BlendSeconds { get; set; } = 6f;

	/// <summary>The grade of the running scene (verification and tuning from scripts), or null.</summary>
	public static TimeOfDayGrade Instance { get; private set; }

	/// <summary>The grade applied right now (blended), for verification.</summary>
	public (float Temperature, float Saturation, float Contrast, float Vignette, float Bloom) Current { get; private set; } = (6500f, 1f, 1f, 0f, 1f);

	private ConditionsDirector _conditions;
	private ColorGrading _grading;
	private ColorAdjustments _adjust;
	private Vignette _vignette;
	private Bloom _bloom;
	private float _bloomBase = -1f;
	private TimeOfDayResource _last;
	private bool _first = true;

	protected override void OnEnabled() => Instance = this;

	protected override void OnUpdate()
	{
		_conditions ??= Components.Get<ConditionsDirector>() ?? Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		var tod = _conditions?.TimeOfDay;
		var cam = Scene.Camera;
		if ( tod is null || cam is null )
		{
			return;
		}

		EnsureComponents( cam.GameObject );
		// The weather greys the picture (Overcast, Rain, Storm: the sea turns grey-green) and darkens the corners a little.
		var grey = _conditions?.Grey ?? 0f;
		var gloom = _conditions?.Gloom ?? 0f;
		var target = (GradeTemperature: tod.GradeTemperature, GradeSaturation: tod.GradeSaturation * (1f - (0.4f * grey)), GradeContrast: tod.GradeContrast,
			GradeVignette: Math.Clamp( tod.GradeVignette + (0.18f * gloom), 0f, 1f ), GradeBloom: tod.GradeBloom * (1f - (0.35f * gloom)));
		if ( _first || _last != tod && BlendSeconds <= 0f )
		{
			Current = target;
			_first = false;
		}
		else
		{
			var k = 1f - MathF.Exp( -Time.Delta * (3f / MathF.Max( 0.1f, BlendSeconds )) );
			Current = (Current.Temperature.LerpTo( target.GradeTemperature, k ), Current.Saturation.LerpTo( target.GradeSaturation, k ),
				Current.Contrast.LerpTo( target.GradeContrast, k ), Current.Vignette.LerpTo( target.GradeVignette, k ), Current.Bloom.LerpTo( target.GradeBloom, k ));
		}

		_last = tod;
		Apply();
	}

	protected override void OnDisabled()
	{
		if ( Instance == this )
		{
			Instance = null;
		}

		foreach ( var c in new Component[] { _grading, _adjust, _vignette } )
		{
			if ( c.IsValid() )
			{
				c.Destroy();
			}
		}

		if ( _bloom.IsValid() && _bloomBase >= 0f )
		{
			_bloom.Strength = _bloomBase;
		}
	}

	private void EnsureComponents( GameObject camera )
	{
		_grading = _grading.IsValid() ? _grading : camera.Components.GetOrCreate<ColorGrading>();
		_adjust = _adjust.IsValid() ? _adjust : camera.Components.GetOrCreate<ColorAdjustments>();
		_vignette = _vignette.IsValid() ? _vignette : camera.Components.GetOrCreate<Vignette>();
		if ( !_bloom.IsValid() )
		{
			_bloom = camera.Components.Get<Bloom>();
			_bloomBase = _bloom.IsValid() ? _bloom.Strength : -1f;
		}
	}

	private void Apply()
	{
		var (temp, sat, con, vig, bloom) = Current;
		_grading.GradingMethod = ColorGrading.GradingType.TemperatureControl;
		_grading.ColorTempK = temp;
		_grading.BlendFactor = 1f;
		_adjust.Saturation = sat;
		_adjust.Contrast = con;
		_vignette.Enabled = vig > 0.01f;
		_vignette.Intensity = vig;
		_vignette.Smoothness = 1f;
		_vignette.Roundness = 1f;
		_vignette.Color = Color.Black;
		if ( _bloom.IsValid() && _bloomBase >= 0f )
		{
			_bloom.Strength = _bloomBase * bloom;
		}
	}
}
