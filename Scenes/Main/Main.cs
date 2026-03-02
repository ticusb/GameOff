using Godot;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Main game controller - manages customers, chairs, queue, and mini-games
/// </summary>
public partial class Main : Node2D
{
	// === MANAGERS ===
	private RhythmManager _rhythmManager;
	private WaveManager _waveManager;

	// === UI REFERENCES ===
	private Label _ratingLabel;
	private Label _waveLabel;
	private Label _bpmLabel;

	// === POSITIONS ===
	private Marker2D _doorPosition;
	private Marker2D[] _queuePositions;
	private Marker2D[] _chairPositions;

	// === CUSTOMER TRACKING ===
	private List<Customer> _customersInQueue = new List<Customer>();
	private Dictionary<int, Customer> _customersInChairs = new Dictionary<int, Customer>();
	private Customer _currentCustomerBeingServed = null;
	private int _currentMiniGameIndex = 0;

	// === SCENES ===
	private PackedScene _customerScene;
	private PackedScene _brushCirclesScene;

	public override void _Ready()
	{
		// Get managers
		_rhythmManager = GetNode<RhythmManager>("/root/RhythmManager");
		_waveManager = GetNode<WaveManager>("/root/WaveManager");

		// Get UI
		_ratingLabel = GetNode<Label>("UI/HUD/RatingLabel");
		_waveLabel = GetNode<Label>("UI/HUD/WaveLabel");
		_bpmLabel = GetNode<Label>("UI/HUD/BpmLabel");

		// Get positions
		_doorPosition = GetNode<Marker2D>("DoorPosition");
		
		var queueContainer = GetNode<Node2D>("QueuePositions");
		_queuePositions = new[]
		{
			queueContainer.GetNode<Marker2D>("QueueSpot1"),
			queueContainer.GetNode<Marker2D>("QueueSpot2"),
			queueContainer.GetNode<Marker2D>("QueueSpot3"),
			queueContainer.GetNode<Marker2D>("QueueSpot4"),
			queueContainer.GetNode<Marker2D>("QueueSpot5")
		};

		var chairContainer = GetNode<Marker2D>("ChairPositions");
		_chairPositions = new[]
		{
			chairContainer.GetNode<Marker2D>("Chair1"),
			chairContainer.GetNode<Marker2D>("Chair2"),
			chairContainer.GetNode<Marker2D>("Chair3")
		};

		// Load scenes
		_customerScene = GD.Load<PackedScene>("res://Scenes/Client/Customer.tscn");
		_brushCirclesScene = GD.Load<PackedScene>("res://Scenes/MiniGames/BrushCircles.tscn");

		// Connect signals
		_rhythmManager.BpmChanged += OnBpmChanged;
		_waveManager.WaveStarted += OnWaveStarted;
		_waveManager.WaveCompleted += OnWaveCompleted;
		_waveManager.RatingChanged += OnRatingChanged;
		_waveManager.GameOverSignal += OnGameOver;

		UpdateUI();

		// Start game after brief delay
		GetTree().CreateTimer(1.0).Timeout += StartGame;
	}

	public override void _Process(double delta)
	{
		// Automatically seat customers in available chairs
		TrySeatingCustomers();
		
		// Check for queue overflow
		if (_customersInQueue.Count > _waveManager.MaxQueueSize)
		{
			HandleQueueOverflow();
		}
	}

	private void StartGame()
	{
		GD.Print("🎮 ========== GAME START ==========");
		_rhythmManager.StartRhythm();
		_waveManager.StartNextWave();
	}

	// === QUEUE & SEATING ===

	private void TrySeatingCustomers()
	{
		// Find available chairs and seat waiting customers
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
		
		GD.Print($"💺 {customer.CustomerName} seated in chair {chairIndex + 1}");
	}

	private void ReorganizeQueue()
	{
		// Move customers to fill queue positions
		for (int i = 0; i < _customersInQueue.Count && i < _queuePositions.Length; i++)
		{
			_customersInQueue[i].MoveToQueuePosition(_queuePositions[i].Position);
		}
	}

	private void HandleQueueOverflow()
	{
		GD.Print("⚠️ Queue overflow!");
		_waveManager.QueueOverflow();
		
		// Remove oldest customer
		var victim = _customersInQueue[0];
		_customersInQueue.RemoveAt(0);
		victim.QueueFree();
		ReorganizeQueue();
	}

	// === CUSTOMER SPAWNING ===

	private void SpawnCustomers(int waveNumber)
	{
		int customerCount = Mathf.CeilToInt(waveNumber * 1.5f);
		GD.Print($"📍 Spawning {customerCount} customers for wave {waveNumber}");

		for (int i = 0; i < customerCount; i++)
		{
			var customer = _customerScene.Instantiate<Customer>();
			customer.CustomerName = $"Customer {i + 1}";
			customer.Position = _doorPosition.Position;
			customer.MaxPatience = Mathf.Max(60f - (waveNumber * 3f), 20f);
			
			customer.PatienceExpired += OnCustomerPatienceExpired;
			
			AddChild(customer);
			_customersInQueue.Add(customer);
			_waveManager.CustomerSeated();
		}

		ReorganizeQueue();
	}

	// === MINI-GAME SYSTEM ===

	private void OnCustomerClicked(Customer customer)
	{
		if (_currentCustomerBeingServed != null)
		{
			GD.Print("⚠️ Already serving another customer!");
			return;
		}

		_currentCustomerBeingServed = customer;
		_currentMiniGameIndex = 0;
		
		GD.Print($"🎮 Starting service for {customer.CustomerName}");
		LaunchNextMiniGame();
	}

	private void LaunchNextMiniGame()
	{
		if (_currentCustomerBeingServed == null || !IsInstanceValid(_currentCustomerBeingServed))
		{
			GD.Print("⚠️ Customer left during service!");
			_currentCustomerBeingServed = null;
			return;
		}

		_currentMiniGameIndex++;
		GD.Print($"🎨 Launching mini-game {_currentMiniGameIndex}/3");

		var miniGame = _brushCirclesScene.Instantiate<BrushCircles>();
		miniGame.RequiredBeats = 5; // 5 notes per mini-game (adjust difficulty)
		miniGame.TimeLimit = 15f;
		miniGame.ScrollSpeed = 200f; // Adjust scroll speed for difficulty
		miniGame.MiniGameCompleted += OnMiniGameCompleted;
		
		GetNode<CanvasLayer>("UI").AddChild(miniGame);
	}

	private void OnMiniGameCompleted(float accuracy)
	{
		GD.Print($"✅ Mini-game completed - Accuracy: {accuracy:F2}");

		var customer = _currentCustomerBeingServed;
		
		// Validate customer still exists
		if (customer == null || !IsInstanceValid(customer) || !customer.IsInService())
		{
			GD.PrintErr("⚠️ Customer invalid during mini-game completion!");
			_currentCustomerBeingServed = null;
			_currentMiniGameIndex = 0;
			return;
		}

		// Complete mini-game for customer
		customer.CompleteMiniGame(accuracy);

		// Launch next mini-game if needed
		if (_currentMiniGameIndex < 3 && customer.IsInService())
		{
			GetTree().CreateTimer(0.5f).Timeout += LaunchNextMiniGame;
		}
		else
		{
			GD.Print($"🏁 All mini-games completed for {customer.CustomerName}");
		}
	}

	// === CUSTOMER EVENT HANDLERS ===

	private void OnCustomerServiceCompleted(Customer customer, bool wasSuccessful)
	{
		GD.Print($"🏁 Service completed for {customer.CustomerName} - Success: {wasSuccessful}");
		
		// Free up chair
		var chairEntry = _customersInChairs.FirstOrDefault(x => x.Value == customer);
		if (!chairEntry.Equals(default(KeyValuePair<int, Customer>)))
		{
			_customersInChairs.Remove(chairEntry.Key);
			GD.Print($"💺 Chair {chairEntry.Key + 1} now available");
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
		
		// Remove from queue and chairs
		_customersInQueue.Remove(customer);
		
		var chairEntry = _customersInChairs.FirstOrDefault(x => x.Value == customer);
		if (!chairEntry.Equals(default(KeyValuePair<int, Customer>)))
		{
			_customersInChairs.Remove(chairEntry.Key);
		}

		// Clear if currently serving
		if (_currentCustomerBeingServed == customer)
		{
			_currentCustomerBeingServed = null;
			_currentMiniGameIndex = 0;
		}
	}

	// === WAVE EVENT HANDLERS ===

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

	private void OnBpmChanged(int newBpm)
	{
		UpdateUI();
		GD.Print($"♪ BPM: {newBpm}");
	}

	private void OnRatingChanged(float newRating)
	{
		UpdateUI();
		
		if (newRating < 2.0f)
		{
			GD.Print("⚠️ WARNING: RATING CRITICAL!");
		}
	}

	private void OnGameOver()
	{
		GD.Print("💀 ========== GAME OVER ==========");
		GD.Print($"Final Wave: {_waveManager.CurrentWave}");
		GD.Print($"Final Rating: {_waveManager.ShopRating:F1} stars");
	}

	// === UI ===

	private void UpdateUI()
	{
		int stars = _waveManager.GetStarCount();
		string starString = new string('⭐', stars);
		_ratingLabel.Text = $"{starString} {_waveManager.ShopRating:F1}";
		_waveLabel.Text = $"Wave: {_waveManager.CurrentWave}";
		_bpmLabel.Text = $"♪ BPM: {_rhythmManager.CurrentBpm}";
	}

	// === INPUT ===

	public override void _Input(InputEvent @event)
	{
		// Debug: Check beat timing with SPACE
		if (@event.IsActionPressed("ui_accept"))
		{
			bool onBeat = _rhythmManager.IsActionOnBeat();
			float accuracy = _rhythmManager.GetTimingAccuracy();
			GD.Print($"🎵 Beat Check - OnBeat: {onBeat}, Accuracy: {accuracy:F2}");
		}

		// Restart with R key
		if (@event is InputEventKey keyEvent && keyEvent.Pressed && keyEvent.Keycode == Key.R)
		{
			GD.Print("♻️ Restarting...");
			GetTree().ReloadCurrentScene();
		}
	}
}
