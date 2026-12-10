namespace WarGB
{
	internal class GameBoy
	{
		// Emulator state booleans.
		public bool Playing { get; private set; }
		private bool _needToStop;
		private bool _stepFrameRequested;
		private bool _stepOpcodeRequested;
		private bool _stepScanlineRequested;

		// Accurately time frames.
		public const float kFps = 59.7f;
		public bool DisplayFrameTime = false;
		private DateTime _lastFrameTime;
		private bool _frameDone;

		// Current count of clock cycles.
		private uint _clocks;
		private const uint kClocksPerFrame = PPU.kDotsPerLine * PPU.kLinesPerFrame;

		// Count of M-cycles.
		private const uint kMCyclePeriod = 256;
		private uint _mCycles;

		// Emulator options for the MainForm.
		private bool _mute = false;

		// Debug output for the MainForm.
		public static string DebugOutput = "";
		public static string DebugStatus = "";

		// Debug output for the log file.
		public static bool ShouldLogOpcodes = false;
		public static string LogOutput = "";
		private static StreamWriter? _logFile = null;

		public GameBoy()
		{
			Reset();
		}

		public void Reset()
		{
			CPU.Instance.Reset();
			Memory.Instance.Reset();
			PPU.Instance.Reset();
			APU.Instance.Reset();
			SGB.Instance.Reset();

			Playing = false;
			_needToStop = false;
			_stepFrameRequested = false;
			_stepOpcodeRequested = false;
			_stepScanlineRequested = false;

			// Retain emulator options.
			//DisplayFrameTime = false;
			_lastFrameTime = DateTime.Now;
			_frameDone = false;

			_clocks = 0;
			_mCycles = 0;

			// NOTE: Retain emulator options.
			//_mute = false;
		}

		// The Game Boy runs in its own thread.
		public void Run()
		{
			// NOTE: We skip any validation or BIOS handling.
			Thread.CurrentThread.Name = "WarGB Game Boy";
			DebugOutput += "Ready to play " + ROM.Instance.Title + "!\n";

			// One loop is one cycle of the master clock.
			while (!_needToStop)
			{
				// Create a log file only if logging is requested.
				if (ShouldLogOpcodes && _logFile == null)
				{
					string logPath = Environment.CurrentDirectory + "\\" + ROM.Instance.Filename + ".log";
					_logFile = new StreamWriter(logPath);
				}

				// Do nothing if we're paused, unless a step was requested.
				if (!Playing && !(_stepFrameRequested || _stepOpcodeRequested || _stepScanlineRequested))
				{
					Thread.Sleep(0);
					continue;
				}

				// When a frame is done, wait until our timing is accurate.
				if (_frameDone)
				{
					double elapsedMs = (DateTime.Now - _lastFrameTime).TotalMilliseconds;
					double msToSleep = 1000 / kFps - elapsedMs;
					if (msToSleep > 0.0d)
					{
						Thread.Sleep(0);
						continue;
					}
					else
					{
						// Update the APU. HACK: This should happen with the PPU.
						APU.Instance.Update();
						// TODO: Is this a better optimization?
						//APU.Instance.FillAudioBuffer();

						_lastFrameTime = DateTime.Now;
						_frameDone = false;

						// Potentially trigger a frame step.
						if (_stepFrameRequested)
						{
							Playing = false;
							_stepFrameRequested = false;
							APU.Instance.Stop();
						}
					}
				}

				// Run the next CPU instruction (or interrupt) and return M-cycles.
				uint cycles = CPU.Instance.Step();

				// Run the timer for each M-cycle retroactively.
				for (uint i = 0; i < cycles; i++)
				{
					_mCycles = (_mCycles % kMCyclePeriod) + 1;
					CPU.Instance.UpdateTimer(_mCycles);
				}

				// NOTE: The CPU runs at one quarter of the master clock.
				// In double speed mode, one M-cycle is 2 clocks instead of 4.
				uint clocksPerMCycle = (uint)(CPU.Instance.DoubleSpeed ? 2 : 4);
				uint clocksToRun = cycles * clocksPerMCycle;

				// Run the T-cycles between M-cycles.
				for (uint i = 0; i < clocksToRun; i++)
				{
					CPU.Instance.UpdateDivider();

					// Step the PPU.
					bool didRender = PPU.Instance.Step();

					// Potentially trigger a scanline step.
					if (didRender && _stepScanlineRequested)
					{
						Playing = false;
						_stepScanlineRequested = false;
						APU.Instance.Stop();
					}

					// Update the APU.
					// TODO: This timing is correct, but runs too slow.
					//APU.Instance.Update();

					_clocks++;

					// Trigger end-of-frame activities, like saving.
					if (_clocks == kClocksPerFrame)
					{
						if (Memory.Instance.SaveNeeded)
						{
							Memory.Instance.Save();
						}

						double elapsedMs = (DateTime.Now - _lastFrameTime).TotalMilliseconds;
						if (DisplayFrameTime)
						{
							double fps = 1000.0d / elapsedMs;
							DebugStatus = $"{elapsedMs:F3}ms, {fps:F1}fps";
						}

						_frameDone = true;
						_clocks -= kClocksPerFrame;
					}
				}

				// Potentially trigger an opcode step.
				if (_stepOpcodeRequested)
				{
					Playing = false;
					_stepOpcodeRequested = false;
					APU.Instance.Stop();
				}

				// Write log output and close, if requested.
				if (_logFile != null && LogOutput.Length > 0)
				{
					_logFile.Write(LogOutput);
					LogOutput = "";

					if (!ShouldLogOpcodes)
					{
						_logFile.Close();
						_logFile = null;
					}
				}
			}

			_logFile?.Close();
			_logFile = null;
		}

		// Stop the emulator and the thread.
		public void Stop()
		{
			_needToStop = true;
			APU.Instance.Stop();
		}

		// Start the emulator.
		public void Play()
		{
			Playing = true;
			APU.Instance.Play();
		}

		// Pause the emulator.
		public void Pause()
		{
			Playing = false;
			APU.Instance.Stop();
		}

		// Step the emulator through one frame.
		public void NextFrame()
		{
			_stepFrameRequested = true;
		}

		// Step the emulator through one opcode.
		public void NextOpcode()
		{
			_stepOpcodeRequested = true;
		}

		// Step the emulator through one scanline.
		public void NextScanline()
		{
			_stepScanlineRequested = true;
		}

		// Mute all sound.
		public void Mute(bool mute)
		{
			_mute = mute;
			APU.Instance.Mute = mute;
		}

		// Mute individual channels.
		public static void MuteChannel(int channel, bool mute)
		{
			APU.Instance.MuteChannels[channel] = mute;
		}

		// Should the background be rendered?
		public static void ShouldRenderBackground(bool shouldRender)
		{
			PPU.Instance.ShouldRenderBackground = shouldRender;
		}

		// Should the window be rendered?
		public static void ShouldRenderWindow(bool shouldRender)
		{
			PPU.Instance.ShouldRenderWindow = shouldRender;
		}

		// Should the objects be rendered?
		public static void ShouldRenderObjects(bool shouldRender)
		{
			PPU.Instance.ShouldRenderObjects = shouldRender;
		}
	}
}
