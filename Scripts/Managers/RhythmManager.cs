using Godot;
using System;

/// <summary>
/// Core rhythm system - everything syncs to this beat
/// This will be an autoload singleton for global access
/// </summary>
public partial class RhythmManager : Node
{
	// Signals for game systems to listen to
	[Signal]
	public delegate void BeatEventHandler();
	
	[Signal]
	public delegate void MeasureEventHandler();
	
	[Signal]
	public delegate void BpmChangedEventHandler(int newBpm);

	// Rhythm properties
	[Export] public int StartingBpm = 80;
	
	public int CurrentBpm { get; private set; } = 80;
	public float BeatInterval { get; private set; } = 0f;
	public float TimeSinceLastBeat { get; private set; } = 0f;
	public int CurrentBeat { get; private set; } = 0;
	public bool IsPlaying { get; private set; } = false;

	// Audio
	private AudioStreamPlayer _audioPlayer;

	public override void _Ready()
	{
		_audioPlayer = new AudioStreamPlayer();
		AddChild(_audioPlayer);
		
		CurrentBpm = StartingBpm;
		CalculateBeatInterval();
		
		GD.Print("RhythmManager initialized at BPM: " + CurrentBpm);
	}

	public override void _Process(double delta)
	{
		if (!IsPlaying)
			return;

		TimeSinceLastBeat += (float)delta;

		// Check if a beat has passed
		if (TimeSinceLastBeat >= BeatInterval)
		{
			TimeSinceLastBeat -= BeatInterval;
			OnBeat();
		}
	}

	public void StartRhythm()
	{
		IsPlaying = true;
		CurrentBeat = 0;
		TimeSinceLastBeat = 0f;
		GD.Print("Rhythm started!");
	}

	public void StopRhythm()
	{
		IsPlaying = false;
		GD.Print("Rhythm stopped");
	}

	public void SetBpm(int newBpm)
	{
		CurrentBpm = newBpm;
		CalculateBeatInterval();
		EmitSignal(SignalName.BpmChanged, newBpm);
		GD.Print($"BPM changed to: {newBpm}");
	}

	public void IncreaseBpm(int amount = 5)
	{
		SetBpm(CurrentBpm + amount);
	}

	private void CalculateBeatInterval()
	{
		// 60 seconds / BPM = seconds per beat
		BeatInterval = 60f / CurrentBpm;
	}

	private void OnBeat()
	{
		CurrentBeat++;
		EmitSignal(SignalName.Beat);

		// Every 4 beats is a measure
		if (CurrentBeat % 4 == 0)
		{
			EmitSignal(SignalName.Measure);
		}
	}

	/// <summary>
	/// Check if an action is "on beat" (within timing window)
	/// </summary>
	/// <param name="tolerance">Fraction of beat interval (0.15 = 15% window)</param>
	public bool IsActionOnBeat(float tolerance = 0.15f)
	{
		float normalizedTime = TimeSinceLastBeat / BeatInterval;
		// Check if we're close to beat (0.0) or just passed it
		return normalizedTime < tolerance || normalizedTime > (1f - tolerance);
	}

	/// <summary>
	/// Get timing accuracy (1.0 = perfect, 0.0 = worst)
	/// </summary>
	public float GetTimingAccuracy()
	{
		float normalizedTime = TimeSinceLastBeat / BeatInterval;
		// Distance from nearest beat (0 or 1)
		float distanceFromBeat = Mathf.Min(normalizedTime, 1f - normalizedTime);
		// Convert to accuracy (closer = higher)
		return 1f - (distanceFromBeat * 2f);
	}

	/// <summary>
	/// Play a music track (pass an AudioStream)
	/// </summary>
	public void PlayMusic(AudioStream musicStream)
	{
		_audioPlayer.Stream = musicStream;
		_audioPlayer.Play();
	}

	public void StopMusic()
	{
		_audioPlayer.Stop();
	}
}
