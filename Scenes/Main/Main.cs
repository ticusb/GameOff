using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main : Node2D
{
	private RhythmManager _rhythmManager;
	private WaveManager _waveManager;

	private Label _ratingLabel;
	private Label _waveLabel;
	private Label _bpmLabel;

	private Marker2D _doorPosition;
	private Marker2D[] _queuePositions;
	private Marker2D[] _chairPositions;

	private List<Customer> _customersInQueue = new List<Customer>();
	private Dictionary<int, Customer> _customersInChairs = new Dictionary<int, Customer>();
	private Customer _currentCustomerBeingServed = null;
	private int _currentMiniGameIndex = 0;

	private PackedScene _customerScene;
	private PackedScene _brushCirclesScene;

	public override void _Ready()
	{
		_rhythmManager = GetNode<RhythmManager>("/root/RhythmManager");
		_waveManager = GetNode<WaveManager>("/root/WaveManager");

		_ratingLabel = GetNode<Label>("UI/HUD/RatingLabel");
		_waveLabel = GetNode<Label>("UI/HUD/WaveLabel");
		_bpmLabel = GetNode<Label>("UI/HUD/BpmLabel");

		_doorPosition = GetNode<Marker2D>("DoorPosition");
		
		var queueContainer = GetNode<Node2D>("QueuePositions");
		_queuePositions = new Marker2D[]
		{
			queueContainer.GetNode<Marker2D>("QueueSpot1"),
			queueContainer.GetNode<Marker2D>("QueueSpot2"),
			queueContainer.GetNode<Marker2D>("QueueSpot3"),
			queueContainer.GetNode<Marker2D>("QueueSpot4"),
			queueContainer.GetNode<Marker2D>("QueueSpot5")
		};

		var chairContainer = GetNode<Marker2D>("ChairPositions");
		_chairPositions = new Marker2D[]
		{
			chairContainer.GetNode<Marker2D>("Chair1"),
			chairContainer.GetNode<Marker2D>("Chair2"),
			chairContainer.GetNode<Marker2D>("Chair3")
		};

		_customerScene = GD.Load<PackedScene>("res://Scenes/Client/Customer.tscn");
		_brushCirclesScene = GD.Load<PackedScene>("res://Scenes/MiniGames/BrushCircles.tscn");

		if (_customerScene == null) GD.PrintErr("❌ Customer scene failed to load!");
		if (_brushCirclesScene == null) GD.PrintErr("❌ BrushCircles scene failed to load!");

		_rhythmManager.Beat += OnBeat;
		_rhythmManager.BpmChanged += OnBpmChanged;
		_waveManager.WaveStarted += OnWaveStarted;
		_waveManager.WaveCompleted += OnWaveCompleted;
		_waveManager.RatingChanged += OnRatingChanged;
		_waveManager.GameOverSignal += OnGameOver;

		UpdateUI();

		GetTree().CreateTimer(1.0).Timeout += StartGame;
	}

	private void StartGame()
	{
		GD.Print("🎮 ========== GAME START ==========");
		_rhythmManager.StartRhythm();
		_waveManager.StartNextWave();
	}

	public override void _Process(double delta)
	{
		TrySeatingCustomers();
		
		// Check for queue overflow
		if (_customersInQueue.Count > _waveManager.MaxQueueSize)
		{
			GD.Print("⚠️ Queue overflow!");
			_waveManager.QueueOverflow();
			
			// Remove oldest in queue
			var victim = _customersInQueue[0];
			_customersInQueue.RemoveAt(0);
			victim.QueueFree();
			ReorganizeQueue();
		}
	}

	private void UpdateUI()
	{
		int stars = _waveManager.GetStarCount();
		string starString = new string('⭐', stars);
		_ratingLabel.Text = $"{starString} {_waveManager.ShopRating:F1}";
		_waveLabel.Text = $"Wave: {_waveManager.CurrentWave}";
		_bpmLabel.Text = $"♪ BPM: {_rhythmManager.CurrentBpm}";
	}

	// ===== QUEUE & SEATING =====

	private void TrySeatingCustomers()
	{
		for (int i = 0; i < _chairPositions.Length; i++)
		{
			if (!_customersInChairs.ContainsKey(i) && _customersInQueue.Count > 0)
			{
				var customer = _customersInQueue[0];
				_customersInQueue.RemoveAt(0);
				
				SeatCustomer(customer, i);
				ReorganizeQueue();
			}
		}
	}

	private void SeatCustomer(Customer customer, int chairIndex)
	{
		_customersInChairs[chairIndex] = customer;
		customer.SitInChair(_chairPositions[chairIndex].Position);
		customer.CustomerClicked += OnCustomerClicked;
		customer.ServiceCompleted += OnCustomerServiceCompleted;
		
		GD.Print($"💺 {customer.CustomerName} seated in chair {chairIndex + 1} - CLICK TO START!");
	}

	private void ReorganizeQueue()
	{
		for (int i = 0; i < _customersInQueue.Count; i++)
		{
			if (i < _queuePositions.Length)
			{
				_customersInQueue[i].MoveToQueuePosition(_queuePositions[i].Position);
			}
		}
	}

	// ===== SPAWNING =====

	private void SpawnCustomers(int waveNumber)
	{
		if (_customerScene == null)
		{
			GD.PrintErr("ERROR: Customer scene not loaded!");
			return;
		}

		int customerCount = Mathf.CeilToInt(waveNumber * 1.5f);
		GD.Print($"📍 Spawning {customerCount} customers for wave {waveNumber}");

		for (int i = 0; i < customerCount; i++)
		{
			var customer = _customerScene.Instantiate<Customer>();
			customer.CustomerName = $"Customer {i + 1}";
			customer.Position = _doorPosition.Position;
			customer.MaxPatience = 60f - (waveNumber * 3f);
			customer.MaxPatience = Mathf.Max(customer.MaxPatience, 20f);
			
			customer.PatienceExpired += OnCustomerPatienceExpired;
			
			AddChild(customer);
			_customersInQueue.Add(customer);
			_waveManager.CustomerSeated();

			GD.Print($"✅ {customer.CustomerName} spawned");
		}

		ReorganizeQueue();
	}

	// ===== MINI-GAME SYSTEM =====

	private void OnCustomerClicked(Customer customer)
	{
		if (_currentCustomerBeingServed != null)
		{
			GD.Print("⚠️ Already serving another customer!");
			return;
		}

		_currentCustomerBeingServed = customer;
		_currentMiniGameIndex = 0;
		
		GD.Print($"🎮 ========== STARTING SERVICE FOR {customer.CustomerName} ==========");
		LaunchNextMiniGame();
	}

	private void LaunchNextMiniGame()
	{
		if (_currentCustomerBeingServed == null || !IsInstanceValid(_currentCustomerBeingServed))
		{
			GD.Print("Customer left!");
			_currentCustomerBeingServed = null;
			return;
		}

		_currentMiniGameIndex++;
		
		GD.Print($"🎨 Launching mini-game {_currentMiniGameIndex}/3...");

		if (_brushCirclesScene == null)
		{
			GD.PrintErr("❌ BrushCircles scene not loaded!");
			return;
		}

		var miniGame = _brushCirclesScene.Instantiate<BrushCircles>();
		miniGame.RequiredSwipes = 3; // Adjust difficulty
		miniGame.TimeLimit = 15f;
		miniGame.MiniGameCompleted += OnMiniGameCompleted;
		
		// Add to UI layer
		GetNode<CanvasLayer>("UI").AddChild(miniGame);
		
		GD.Print("✅ Mini-game UI launched!");
	}

	private void OnMiniGameCompleted(float accuracy)
	{
		GD.Print($"✅ Mini-game completed with accuracy: {accuracy:F2}");

		// Store reference locally to avoid race conditions
		var customer = _currentCustomerBeingServed;
		
		// Early exit if customer is gone
		if (customer == null || !IsInstanceValid(customer))
		{
			GD.PrintErr("⚠️ Customer reference lost during minigame completion!");
			_currentCustomerBeingServed = null;
			_currentMiniGameIndex = 0;
			return;
		}

		// Validate customer is still in correct state
		if (!customer.IsInService())
		{
			GD.PrintErr($"⚠️ Customer {customer.CustomerName} is no longer in service state!");
			_currentCustomerBeingServed = null;
			_currentMiniGameIndex = 0;
			return;
		}

		// Complete the minigame
		customer.CompleteMiniGame(accuracy);

		// Check if more mini-games needed (using local reference)
		if (_currentMiniGameIndex < 3 && customer.IsInService())
		{
			// Small delay before next mini-game
			GetTree().CreateTimer(0.5f).Timeout += LaunchNextMiniGame;
		}
		else
		{
			GD.Print($"🏁 All {_currentMiniGameIndex} minigames completed for {customer.CustomerName}");
		}
	}

	private void OnCustomerServiceCompleted(Customer customer, bool wasSuccessful)
	{
		GD.Print($"🏁 Service completed for {customer.CustomerName} - Success: {wasSuccessful}");
		
		// Free up chair
		var chairEntry = _customersInChairs.FirstOrDefault(x => x.Value == customer);
		if (!chairEntry.Equals(default(KeyValuePair<int, Customer>)))
		{
			_customersInChairs.Remove(chairEntry.Key);
			GD.Print($"💺 Chair {chairEntry.Key + 1} is now available");
		}

		// Clear current customer reference
		if (_currentCustomerBeingServed == customer)
		{
			_currentCustomerBeingServed = null;
			_currentMiniGameIndex = 0;
		}
	}

	private void OnCustomerPatienceExpired(Customer customer)
	{
		GD.Print($"⏰ {customer.CustomerName} patience expired!");
		
		_customersInQueue.Remove(customer);
		
		var chairEntry = _customersInChairs.FirstOrDefault(x => x.Value == customer);
		if (!chairEntry.Equals(default(KeyValuePair<int, Customer>)))
		{
			_customersInChairs.Remove(chairEntry.Key);
		}

		if (_currentCustomerBeingServed == customer)
		{
			_currentCustomerBeingServed = null;
			_currentMiniGameIndex = 0;
		}
	}

	// ===== SIGNAL HANDLERS =====

	private void OnBeat()
	{
		// Beat feedback (optional visual pulse)
	}

	private void OnBpmChanged(int newBpm)
	{
		UpdateUI();
		GD.Print($"♪ BPM: {newBpm}");
	}

	private void OnWaveStarted(int waveNumber)
	{
		UpdateUI();
		GD.Print($"🌊 ========== WAVE {waveNumber} START ==========");
		SpawnCustomers(waveNumber);
	}

	private void OnWaveCompleted(int waveNumber)
	{
		GD.Print($"✅ ========== WAVE {waveNumber} COMPLETE ==========");
	}

	private void OnRatingChanged(float newRating)
	{
		UpdateUI();
		
		if (newRating < 2.0f)
		{
			GD.Print("⚠️ ⚠️ ⚠️ WARNING: RATING CRITICAL! ⚠️ ⚠️ ⚠️");
		}
	}

	private void OnGameOver()
	{
		GD.Print("💀 ========== BANKRUPT! GAME OVER ==========");
		GD.Print($"Final Wave: {_waveManager.CurrentWave}");
		GD.Print($"Final Rating: {_waveManager.ShopRating:F1} stars");
	}

	public override void _Input(InputEvent @event)
	{
		// Debug: Check beat timing with SPACE
		if (@event.IsActionPressed("ui_accept"))
		{
			bool onBeat = _rhythmManager.IsActionOnBeat();
			float accuracy = _rhythmManager.GetTimingAccuracy();
			GD.Print($"🎵 Beat Check - OnBeat: {onBeat}, Accuracy: {accuracy:F2}");
		}

		// Restart with R key instead of ESC (ESC is reserved for Godot)
		if (@event is InputEventKey keyEvent && keyEvent.Pressed && keyEvent.Keycode == Key.R)
		{
			GD.Print("♻️ Restarting...");
			GetTree().ReloadCurrentScene();
		}
	}
}
