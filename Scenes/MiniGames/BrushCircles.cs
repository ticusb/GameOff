using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Brush Swipes Mini-Game - Click and drag brush in indicated directions
/// FINAL: Fixed beat timing - all indicators pulse together!
/// </summary>
public partial class BrushCircles : Control
{
	[Signal]
	public delegate void MiniGameCompletedEventHandler(float accuracy);

	// Game settings
	[Export] public int RequiredSwipes = 5;
	[Export] public float TimeLimit = 20f;
	[Export] public float MinSwipeDistance = 100f;
	[Export] public float SwipeSpeedThreshold = 300f;
	
	private float _timeRemaining;
	private int _swipesCompleted = 0;
	private float _totalAccuracy = 0f;

	// Brush state
	private bool _isHoldingBrush = false;
	private Vector2 _brushStartPosition;
	private List<Vector2> _currentStroke = new List<Vector2>();
	private List<float> _strokeTimestamps = new List<float>();
	private SwipeDirection _lastDetectedDirection = SwipeDirection.None;
	private SwipeDirection _targetDirection = SwipeDirection.None;
	private Vector2 _strokeStartPos;
	private float _lastSwipeTime = 0f;
	private float _swipeCooldown = 0.3f;

	// 8 Directions
	public enum SwipeDirection
	{
		None,
		Up,        
		UpRight,   
		Right,     
		DownRight, 
		Down,      
		DownLeft,  
		Left,      
		UpLeft     
	}

	// References
	private RhythmManager _rhythmManager;
	private Line2D _brushTrail;
	private Control _head;
	private ColorRect _brush;
	private ColorRect _beatIndicator;
	private Label _instructionsLabel;
	private Label _scoreLabel;
	private ProgressBar _progressBar;
	private Control _directionIndicator;
	private Label _directionLabel;

	// Beat tracking
	private int _swipesOnBeat = 0;
	private int _totalSwipes = 0;
	
	// Cleanup flag
	private bool _isCleanedUp = false;
	
	// Current game time
	private float _currentTime = 0f;

	public override void _Ready()
	{
		_rhythmManager = GetNode<RhythmManager>("/root/RhythmManager");
		
		// Get UI references
		_brushTrail = GetNodeOrNull<Line2D>("BrushTrail");
		_head = GetNodeOrNull<Control>("Head");
		_brush = GetNodeOrNull<ColorRect>("Brush");
		_beatIndicator = GetNodeOrNull<ColorRect>("BeatIndicator");
		_instructionsLabel = GetNodeOrNull<Label>("UI/Instructions");
		_scoreLabel = GetNodeOrNull<Label>("UI/ScoreLabel");
		_progressBar = GetNodeOrNull<ProgressBar>("UI/ProgressBar");
		_directionIndicator = GetNodeOrNull<Control>("DirectionIndicator");
		_directionLabel = GetNodeOrNull<Label>("DirectionIndicator/DirectionLabel");

		if (_brush == null) GD.PrintErr("❌ Brush not found!");
		if (_directionIndicator == null) GD.PrintErr("❌ DirectionIndicator not found!");

		// Store brush start position
		if (_brush != null)
		{
			_brushStartPosition = _brush.Position;
		}

		// Setup
		_timeRemaining = TimeLimit;
		if (_progressBar != null)
		{
			_progressBar.MaxValue = RequiredSwipes;
			_progressBar.Value = 0;
		}

		// Pick first random direction
		PickNewTargetDirection();
		
		UpdateUI();

		// Connect to rhythm
		if (_rhythmManager != null)
		{
			_rhythmManager.Beat += OnBeat;
		}
		
		GD.Print("🎮 BrushCircles ready! Watch the beat indicator and direction arrow - they pulse together!");
	}

	public override void _ExitTree()
	{
		Cleanup();
	}

	private void Cleanup()
	{
		if (_isCleanedUp) return;
		_isCleanedUp = true;

		if (_rhythmManager != null && IsInstanceValid(_rhythmManager))
		{
			_rhythmManager.Beat -= OnBeat;
		}
		
		GD.Print("🧹 BrushCircles cleaned up");
	}

	public override void _Process(double delta)
	{
		if (_isCleanedUp) return;

		_currentTime += (float)delta;

		// Timer
		_timeRemaining -= (float)delta;
		if (_timeRemaining <= 0)
		{
			EndMiniGame();
			return;
		}

		// Update beat indicator fade (smooth fade, not pulse)
		if (_beatIndicator != null && IsInstanceValid(_beatIndicator))
		{
			var color = _beatIndicator.Color;
			color.A = Mathf.Max(0, color.A - (float)delta * 3f); // Faster fade
			_beatIndicator.Color = color;
		}

		// Check for deliberate swipe completion while holding brush
		if (_isHoldingBrush && _currentStroke.Count > 0)
		{
			CheckForSwipeCompletion();
		}

		UpdateUI();
	}

	public override void _Input(InputEvent @event)
	{
		if (_isCleanedUp) return;

		if (@event is InputEventMouseButton mouseButton)
		{
			if (mouseButton.ButtonIndex == MouseButton.Left && mouseButton.Pressed)
			{
				if (_brush != null && IsClickingBrush(mouseButton.Position))
				{
					GrabBrush(mouseButton.Position);
				}
			}
			else if (mouseButton.ButtonIndex == MouseButton.Left && !mouseButton.Pressed)
			{
				if (_isHoldingBrush)
				{
					EvaluateFinalStroke();
					ReleaseBrush();
				}
			}
		}

		if (@event is InputEventMouseMotion mouseMotion && _isHoldingBrush)
		{
			DragBrush(mouseMotion.Position);
		}
	}

	private bool IsClickingBrush(Vector2 mousePos)
	{
		if (_brush == null) return false;
		
		Rect2 brushRect = new Rect2(_brush.GlobalPosition, _brush.Size);
		return brushRect.HasPoint(mousePos);
	}

	private void GrabBrush(Vector2 mousePos)
	{
		_isHoldingBrush = true;
		_currentStroke.Clear();
		_strokeTimestamps.Clear();
		_lastDetectedDirection = SwipeDirection.None;
		_strokeStartPos = mousePos;
		
		if (_brushTrail != null && IsInstanceValid(_brushTrail))
		{
			_brushTrail.ClearPoints();
		}

		GD.Print("🖌️ Grabbed brush! Swipe FAST in the arrow direction!");
	}

	private void DragBrush(Vector2 mousePos)
	{
		if (_brush != null && IsInstanceValid(_brush))
		{
			_brush.Position = mousePos - GlobalPosition - _brush.Size / 2;
		}

		_currentStroke.Add(mousePos);
		_strokeTimestamps.Add(_currentTime);

		if (_brushTrail != null && IsInstanceValid(_brushTrail))
		{
			_brushTrail.AddPoint(mousePos - GlobalPosition);
		}
	}

	private void CheckForSwipeCompletion()
	{
		if (_currentStroke.Count < 15) return;
		if (_currentTime - _lastSwipeTime < _swipeCooldown) return;

		int lookbackPoints = Mathf.Min(10, _currentStroke.Count);
		float recentTime = _strokeTimestamps[_currentStroke.Count - 1] - 
						   _strokeTimestamps[_currentStroke.Count - lookbackPoints];
		
		if (recentTime <= 0) return;
		
		Vector2 recentStart = _currentStroke[_currentStroke.Count - lookbackPoints];
		Vector2 recentEnd = _currentStroke[_currentStroke.Count - 1];
		float recentDistance = recentStart.DistanceTo(recentEnd);
		float recentSpeed = recentDistance / recentTime;

		if (recentSpeed > SwipeSpeedThreshold)
		{
			Vector2 strokeVector = recentEnd - _strokeStartPos;
			float strokeDistance = strokeVector.Length();
			
			if (strokeDistance >= MinSwipeDistance)
			{
				SwipeDirection direction = GetSwipeDirection(strokeVector);
				
				if (direction != SwipeDirection.None && direction != _lastDetectedDirection)
				{
					_lastDetectedDirection = direction;
					EvaluateSwipe(direction, strokeDistance);
					
					_strokeStartPos = recentEnd;
					_lastSwipeTime = _currentTime;
				}
			}
		}
	}

	private void EvaluateFinalStroke()
	{
		if (_currentStroke.Count < 5) return;

		Vector2 strokeVector = _currentStroke[_currentStroke.Count - 1] - _strokeStartPos;
		float distance = strokeVector.Length();
		
		if (distance >= MinSwipeDistance)
		{
			SwipeDirection direction = GetSwipeDirection(strokeVector);
			if (direction != SwipeDirection.None)
			{
				EvaluateSwipe(direction, distance);
			}
		}
	}

	private void EvaluateSwipe(SwipeDirection direction, float distance)
	{
		GD.Print($"🎯 Swipe: {direction} ({distance:F0}px)");

		bool isCorrectDirection = (direction == _targetDirection);
		
		if (!isCorrectDirection)
		{
			GD.Print($"⏭️ Wrong direction: {direction} (need {_targetDirection})");
			return;
		}

		_totalSwipes++;

		bool onBeat = _rhythmManager?.IsActionOnBeat(0.25f) ?? false;
		float accuracy = _rhythmManager?.GetTimingAccuracy() ?? 0.5f;

		if (onBeat)
		{
			_swipesOnBeat++;
			GD.Print($"✨ PERFECT! {direction} on beat! Accuracy: {accuracy:F2}");
		}
		else
		{
			GD.Print($"✓ Good {direction} swipe! Accuracy: {accuracy:F2}");
		}

		_swipesCompleted++;
		_totalAccuracy += accuracy;
		
		if (_progressBar != null && IsInstanceValid(_progressBar))
		{
			_progressBar.Value = _swipesCompleted;
		}

		FlashCorrectFeedback();
		PickNewTargetDirection();

		if (_swipesCompleted >= RequiredSwipes)
		{
			EndMiniGame();
		}
	}

	private void ReleaseBrush()
	{
		_isHoldingBrush = false;
		
		if (_brush != null && IsInstanceValid(_brush))
		{
			var tween = CreateTween();
			tween.TweenProperty(_brush, "position", _brushStartPosition, 0.3f);
		}

		GetTree().CreateTimer(0.5f).Timeout += () =>
		{
			if (_brushTrail != null && IsInstanceValid(_brushTrail))
			{
				_brushTrail.ClearPoints();
			}
		};

		_currentStroke.Clear();
		_strokeTimestamps.Clear();
		_lastDetectedDirection = SwipeDirection.None;
		
		GD.Print("🖌️ Released brush");
	}

	private void PickNewTargetDirection()
	{
		var directions = new SwipeDirection[]
		{
			SwipeDirection.Up,
			SwipeDirection.UpRight,
			SwipeDirection.Right,
			SwipeDirection.DownRight,
			SwipeDirection.Down,
			SwipeDirection.DownLeft,
			SwipeDirection.Left,
			SwipeDirection.UpLeft
		};
		
		SwipeDirection newDirection;
		do
		{
			int randomIndex = (int)(GD.Randi() % directions.Length);
			newDirection = directions[randomIndex];
		}
		while (newDirection == _targetDirection);

		_targetDirection = newDirection;
		UpdateDirectionIndicator();
		
		GD.Print($"🎯 New target: {_targetDirection}");
	}

	private void UpdateDirectionIndicator()
	{
		if (_directionIndicator == null || _directionLabel == null) return;
		if (!IsInstanceValid(_directionIndicator) || !IsInstanceValid(_directionLabel)) return;

		string arrow = GetDirectionArrow(_targetDirection);
		_directionLabel.Text = arrow;

		// Reset modulate when changing direction
		if (_directionIndicator is ColorRect indicator)
		{
			indicator.Modulate = Colors.White;
			indicator.Color = new Color(1f, 0.9f, 0.3f, 0.8f);
		}
	}

	private string GetDirectionArrow(SwipeDirection direction)
	{
		return direction switch
		{
			SwipeDirection.Up => "⬆",
			SwipeDirection.UpRight => "↗",
			SwipeDirection.Right => "➡",
			SwipeDirection.DownRight => "↘",
			SwipeDirection.Down => "⬇",
			SwipeDirection.DownLeft => "↙",
			SwipeDirection.Left => "⬅",
			SwipeDirection.UpLeft => "↖",
			_ => "?"
		};
	}

	private void FlashCorrectFeedback()
	{
		if (_directionIndicator == null || !IsInstanceValid(_directionIndicator)) return;

		// Just change color briefly, don't tween to avoid conflicts with beat pulse
		if (_directionIndicator is ColorRect indicator)
		{
			indicator.Modulate = new Color(0, 1, 0, 1); // Bright green
			
			GetTree().CreateTimer(0.2f).Timeout += () =>
			{
				if (indicator != null && IsInstanceValid(indicator))
				{
					indicator.Modulate = Colors.White;
				}
			};
		}
	}

	private SwipeDirection GetSwipeDirection(Vector2 swipeVector)
	{
		float angle = swipeVector.Angle();
		float degrees = angle * (180f / Mathf.Pi);
		
		if (degrees < 0) degrees += 360f;

		if (degrees >= 337.5f || degrees < 22.5f)
			return SwipeDirection.Right;
		else if (degrees >= 22.5f && degrees < 67.5f)
			return SwipeDirection.DownRight;
		else if (degrees >= 67.5f && degrees < 112.5f)
			return SwipeDirection.Down;
		else if (degrees >= 112.5f && degrees < 157.5f)
			return SwipeDirection.DownLeft;
		else if (degrees >= 157.5f && degrees < 202.5f)
			return SwipeDirection.Left;
		else if (degrees >= 202.5f && degrees < 247.5f)
			return SwipeDirection.UpLeft;
		else if (degrees >= 247.5f && degrees < 292.5f)
			return SwipeDirection.Up;
		else if (degrees >= 292.5f && degrees < 337.5f)
			return SwipeDirection.UpRight;
		
		return SwipeDirection.None;
	}

	private void OnBeat()
	{
		if (_isCleanedUp) return;

		// CRITICAL: All visual indicators pulse on the SAME beat
		
		// 1. Flash beat indicator (yellow flash that fades)
		if (_beatIndicator != null && IsInstanceValid(_beatIndicator))
		{
			_beatIndicator.Color = new Color(1, 1, 0, 1); // Full opacity yellow
		}
		
		// 2. Pulse the head (scale animation)
		if (_head != null && IsInstanceValid(_head))
		{
			var headTween = CreateTween();
			headTween.SetParallel(false);
			headTween.TweenProperty(_head, "scale", Vector2.One * 1.1f, 0.08f).SetEase(Tween.EaseType.Out);
			headTween.TweenProperty(_head, "scale", Vector2.One, 0.12f).SetEase(Tween.EaseType.In);
		}

		// 3. Pulse direction indicator (scale animation, synchronized with head)
		if (_directionIndicator != null && IsInstanceValid(_directionIndicator))
		{
			var dirTween = CreateTween();
			dirTween.SetParallel(false);
			dirTween.TweenProperty(_directionIndicator, "scale", Vector2.One * 1.15f, 0.08f).SetEase(Tween.EaseType.Out);
			dirTween.TweenProperty(_directionIndicator, "scale", Vector2.One, 0.12f).SetEase(Tween.EaseType.In);
		}
		
		// Debug: Confirm beat timing
		// GD.Print($"🎵 BEAT! Time: {_rhythmManager.TimeSinceLastBeat:F3}s");
	}

	private void UpdateUI()
	{
		if (_isCleanedUp) return;

		if (_scoreLabel != null && IsInstanceValid(_scoreLabel))
		{
			string holdText = _isHoldingBrush ? "🖌️ BRUSHING" : "Click brush!";
			_scoreLabel.Text = $"Swipes: {_swipesCompleted}/{RequiredSwipes}\n{holdText}";
		}
		
		if (_instructionsLabel != null && IsInstanceValid(_instructionsLabel))
		{
			_instructionsLabel.Text = $"Swipe FAST when beat indicator flashes!\nTime: {_timeRemaining:F1}s";
		}
	}

	private void EndMiniGame()
	{
		if (_isCleanedUp) return;

		float finalAccuracy = _swipesCompleted > 0 ? _totalAccuracy / _swipesCompleted : 0f;
		float beatBonus = _totalSwipes > 0 ? (float)_swipesOnBeat / _totalSwipes : 0f;
		finalAccuracy = (finalAccuracy + beatBonus) / 2f;

		GD.Print($"🎊 Mini-game complete! Accuracy: {finalAccuracy:F2} ({_swipesOnBeat}/{_totalSwipes} on beat)");
		
		Cleanup();
		EmitSignal(SignalName.MiniGameCompleted, finalAccuracy);

		GetTree().CreateTimer(0.5f).Timeout += () =>
		{
			if (IsInstanceValid(this))
			{
				QueueFree();
			}
		};
	}
}
