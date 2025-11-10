using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Brush Circles Mini-Game - Draw circular motions on beat
/// </summary>
public partial class BrushCircles : Control
{
	[Signal]
	public delegate void MiniGameCompletedEventHandler(float accuracy);

	// Game settings
	[Export] public int RequiredCircles = 5;
	[Export] public float TimeLimit = 20f;
	
	private float _timeRemaining;
	private int _circlesCompleted = 0;
	private float _totalAccuracy = 0f;

	// Drawing
	private bool _isDrawing = false;
	private List<Vector2> _currentStroke = new List<Vector2>();
	private Vector2 _strokeStartPos;
	private float _strokeStartAngle;
	private float _totalRotation = 0f;

	// References
	private RhythmManager _rhythmManager;
	private Line2D _brushTrail;
	private Control _head;
	private ColorRect _beatIndicator;
	private Label _instructionsLabel;
	private Label _scoreLabel;
	private ProgressBar _progressBar;

	// Beat tracking
	private int _strokesOnBeat = 0;
	private int _totalStrokes = 0;

	public override void _Ready()
	{
		_rhythmManager = GetNode<RhythmManager>("/root/RhythmManager");
		
		// Get UI references
		_brushTrail = GetNode<Line2D>("BrushTrail");
		_head = GetNode<Control>("Head");
		_beatIndicator = GetNode<ColorRect>("BeatIndicator");
		_instructionsLabel = GetNode<Label>("UI/Instructions");
		_scoreLabel = GetNode<Label>("UI/ScoreLabel");
		_progressBar = GetNode<ProgressBar>("UI/ProgressBar");

		// Setup
		_timeRemaining = TimeLimit;
		_progressBar.MaxValue = RequiredCircles;
		_progressBar.Value = 0;
		
		UpdateUI();

		// Connect to rhythm
		_rhythmManager.Beat += OnBeat;
	}

	public override void _Process(double delta)
	{
		// Timer
		_timeRemaining -= (float)delta;
		if (_timeRemaining <= 0)
		{
			EndMiniGame();
			return;
		}

		// Update beat indicator fade
		var color = _beatIndicator.Color;
		color.A = Mathf.Max(0, color.A - (float)delta * 2f);
		_beatIndicator.Color = color;
	}

	public override void _Input(InputEvent @event)
	{
		// Mouse drawing
		if (@event is InputEventMouseButton mouseButton)
		{
			if (mouseButton.ButtonIndex == MouseButton.Left)
			{
				if (mouseButton.Pressed)
				{
					StartStroke(mouseButton.Position);
				}
				else
				{
					EndStroke();
				}
			}
		}

		if (@event is InputEventMouseMotion mouseMotion && _isDrawing)
		{
			ContinueStroke(mouseMotion.Position);
		}
	}

	private void StartStroke(Vector2 position)
	{
		_isDrawing = true;
		_currentStroke.Clear();
		_currentStroke.Add(position);
		_strokeStartPos = position;
		_totalRotation = 0f;
		
		// Calculate starting angle from head center
		Vector2 headCenter = _head.GlobalPosition + _head.Size / 2;
		_strokeStartAngle = (position - headCenter).Angle();

		_brushTrail.ClearPoints();
		// Convert global position to local position for Line2D
		_brushTrail.AddPoint(position - GlobalPosition);
	}

	private void ContinueStroke(Vector2 position)
	{
		_currentStroke.Add(position);
		// Convert global position to local position for Line2D
		_brushTrail.AddPoint(position - GlobalPosition);

		// Calculate rotation
		if (_currentStroke.Count > 1)
		{
			Vector2 headCenter = _head.GlobalPosition + _head.Size / 2;
			Vector2 lastPos = _currentStroke[_currentStroke.Count - 2];
			
			float lastAngle = (lastPos - headCenter).Angle();
			float currentAngle = (position - headCenter).Angle();
			
			float angleDiff = currentAngle - lastAngle;
			
			// Normalize angle difference to -PI to PI
			while (angleDiff > Mathf.Pi) angleDiff -= Mathf.Tau;
			while (angleDiff < -Mathf.Pi) angleDiff += Mathf.Tau;
			
			_totalRotation += angleDiff;
		}
	}

	private void EndStroke()
	{
		if (!_isDrawing) return;
		
		_isDrawing = false;
		_totalStrokes++;

		// Check if this was a valid circle
		float rotationInDegrees = Mathf.Abs(_totalRotation) * (180f / Mathf.Pi);
		bool isCircle = rotationInDegrees >= 270f; // At least 3/4 circle

		if (isCircle)
		{
			// Check if on beat
			bool onBeat = _rhythmManager.IsActionOnBeat(0.2f);
			float accuracy = _rhythmManager.GetTimingAccuracy();

			if (onBeat)
			{
				_strokesOnBeat++;
				GD.Print($"✨ PERFECT! Circle on beat! Accuracy: {accuracy:F2}");
			}
			else
			{
				GD.Print($"Circle completed, but off-beat. Accuracy: {accuracy:F2}");
			}

			_circlesCompleted++;
			_totalAccuracy += accuracy;
			_progressBar.Value = _circlesCompleted;

			UpdateUI();

			// Check completion
			if (_circlesCompleted >= RequiredCircles)
			{
				EndMiniGame();
			}
		}

		// Clear trail after short delay
		GetTree().CreateTimer(0.5f).Timeout += () => _brushTrail.ClearPoints();
	}

	private void OnBeat()
	{
		// Visual pulse on beat
		_beatIndicator.Color = new Color(1, 1, 0, 1); // Yellow flash
		
		// Pulse the head slightly
		var tween = CreateTween();
		tween.TweenProperty(_head, "scale", Vector2.One * 1.1f, 0.1f);
		tween.TweenProperty(_head, "scale", Vector2.One, 0.1f);
	}

	private void UpdateUI()
	{
		_scoreLabel.Text = $"Circles: {_circlesCompleted}/{RequiredCircles}";
		_instructionsLabel.Text = $"Draw circles on beat! Time: {_timeRemaining:F1}s";
	}

	private void EndMiniGame()
	{
		_rhythmManager.Beat -= OnBeat;

		// Calculate final accuracy
		float finalAccuracy = _circlesCompleted > 0 ? _totalAccuracy / _circlesCompleted : 0f;
		
		// Bonus for doing strokes on beat
		float beatBonus = _totalStrokes > 0 ? (float)_strokesOnBeat / _totalStrokes : 0f;
		finalAccuracy = (finalAccuracy + beatBonus) / 2f;

		GD.Print($"Mini-game complete! Accuracy: {finalAccuracy:F2}");
		EmitSignal(SignalName.MiniGameCompleted, finalAccuracy);

		// Close after brief delay
		GetTree().CreateTimer(1.0f).Timeout += QueueFree;
	}
}
