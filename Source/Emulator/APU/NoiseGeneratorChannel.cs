using NAudio.Wave.SampleProviders;

namespace WarGB
{
	// A noise generator for sound channel 4.
	internal class NoiseGeneratorProvider : SampleProvider
	{
		public NoiseGeneratorProvider()
		{
			// The wave table holds exactly one frame of audio data.
			_frequency = GameBoy.kFps;

			Array.Clear(_waveTable);
		}

		public void BuildWaveform(int start, int samples, bool on)
		{
			int length = kSampleRate / samples;

			// The "noise" waveform is actually an on or off, but toggled "randomly."
			for (int i = 0; i < length; i++)
			{
				int offset = start * length + i;
				_waveTable[offset] = on ? 1.0f : 0.0f;
			}
		}
	}

	// Sound channel 4 is a noise generator.
	internal class NoiseGeneratorChannel : Channel
	{
		private readonly NoiseGeneratorProvider _noiseGeneratorProvider = new();

		// The envelope settings. (NR42, 0xFF21)
		private uint _currentEnvelopeValue = 0;
		public uint DefaultEnvelopeValue { get; private set; } = 0;
		public bool EnvelopeUpDown = false;
		private uint _currentEnvelopeStep = 0;
		public uint LengthOfEnvelopeSteps { get; private set; } = 0;

		// The frequency settings. (NR43, 0xFF22)
		public int ShiftClockFrequency = 0;
		public bool CounterSteps = false;
		public uint DivisionRatioFrequency = 0;

		// The LFSR for noise generation.
		private ushort _lfsr = 0xABCD;		// A random value.

		public NoiseGeneratorChannel() : base(64)
		{
			_waveOut.Init(new SampleToWaveProvider(_noiseGeneratorProvider));
		}

		public override void UpdateDiv(ushort divApu)
		{
			// Update length timer.
			base.UpdateDiv(divApu);

			if (!SoundOn)
			{
				return;
			}

			// DIV-APU runs at 512Hz, envelope sweep at 64Hz
			if (divApu % 8 == 0)
			{
				// Apply the envelope sweep, if it's enabled.
				if (LengthOfEnvelopeSteps != 0)
				{
					_currentEnvelopeStep++;
					if (_currentEnvelopeStep >= LengthOfEnvelopeSteps)
					{
						if (EnvelopeUpDown && _currentEnvelopeValue < 15)
						{
							_currentEnvelopeValue++;
						}
						else if (!EnvelopeUpDown && _currentEnvelopeValue > 0)
						{
							_currentEnvelopeValue--;
						}
						_currentEnvelopeStep = 0;
					}
				}
			}
		}

		public override void Update()
		{
			// Are we muted?
			if (APU.Instance.Mute || APU.Instance.MuteChannels[3] || !APU.Instance.IsOn() || !SoundOn)
			{
				_noiseGeneratorProvider._leftVolume = 0.0f;
				_noiseGeneratorProvider._rightVolume = 0.0f;
			}
			else
			{
				// Set volume levels.
				_noiseGeneratorProvider._leftVolume = APU.Instance.Channel4LeftOn ? _currentEnvelopeValue / 15.0f : 0.0f;
				_noiseGeneratorProvider._rightVolume = APU.Instance.Channel4RightOn ? _currentEnvelopeValue / 15.0f : 0.0f;

				// Update the frequency.
				float divider = DivisionRatioFrequency == 0 ? 0.5f : DivisionRatioFrequency;
				float periodValue = divider * (2 << ShiftClockFrequency);
				float newFrequency = 262144 / periodValue;      // times per second

				// TODO: Update is called at 60 fps, so we need the LFSR to catch up.
				int steps = (int)(newFrequency / GameBoy.kFps);
				for (int i = 0; i < steps; ++i)
				{
					// Perform the random shift shenanigans.
					bool bit0 = (_lfsr & 0x01) != 0x00;
					bool bit1 = ((_lfsr >> 1) & 0x01) != 0x00;
					bool bit15 = bit0 == bit1;
					_lfsr &= 0x7FFF;
					if (bit15)
					{
						_lfsr |= 0x8000;
					}
					if (CounterSteps)
					{
						_lfsr &= 0xFF7F;
						if (bit15)
						{
							_lfsr |= 0x0080;
						}
					}
					_lfsr >>= 1;
					bit0 = (_lfsr & 0x01) != 0x00;

					// Write bit 0 to the waveform in the appropriate location.
					_noiseGeneratorProvider.BuildWaveform(i, steps, bit0);
				}
			}

			// Fill the audio buffer with the latest wave table data.
			_noiseGeneratorProvider.FillAudioBuffer();
		}

		public void SetDefaultEnvelopeValue(uint defaultEnvelopeValue)
		{
			_currentEnvelopeValue = defaultEnvelopeValue;
			DefaultEnvelopeValue = defaultEnvelopeValue;
		}

		public void SetLengthOfEnvelopeSteps(uint lengthOfEnvelopeSteps)
		{
			_currentEnvelopeStep = 0;
			LengthOfEnvelopeSteps = lengthOfEnvelopeSteps;
		}
	}
}
