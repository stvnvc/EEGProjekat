using Common;
using System;
using System.Globalization;
using System.IO;
using System.ServiceModel;

namespace Server
{
	[ServiceBehavior(InstanceContextMode = InstanceContextMode.Single, ConcurrencyMode = ConcurrencyMode.Single)]
	public class EegService : IEegService, IDisposable
	{
		private readonly string storageRoot = EegConfiguration.StoragePath;
		private FileStream sessionStream;
		private FileStream rejectsStream;

		private StreamWriter sessionWriter;
		private StreamWriter rejectsWriter;

		private EegSample previousSample;
		private int samplesReceived;
		private string currentParticipantId;
		private string currentSessionDirectory;
		private readonly object lockObject = new object();

		public event EventHandler<string> OnTransferStarted;
		public event EventHandler<string> OnSampleReceived;
		public event EventHandler<string> OnTransferCompleted;
		public event EventHandler<string> OnWarningRaised;

		public EegService()
		{
			OnTransferStarted += (s, m) => 
			{
				Console.WriteLine();
				Console.WriteLine("--- POCETAK SESIJE ---");
				Console.WriteLine(m);
				Console.WriteLine();
			};
			
			OnSampleReceived += (s, m) => 
			{
				// Nemamo ispis za svaki sample
			};
			
			OnTransferCompleted += (s, m) => 
			{
				Console.WriteLine();
				Console.WriteLine("--- SESIJA ZAVRSENA ---");
				Console.WriteLine(m);
				Console.WriteLine();
			};
			
			OnWarningRaised += (s, m) => 
			{
				Console.WriteLine();
				Console.WriteLine("*** UPOZORENJE***");
				Console.WriteLine(m);
				Console.WriteLine();
			};
		}

		public Ack StartSession(EegMeta meta)
		{
			lock (lockObject)
			{
				if (meta == null)
					throw new FaultException<DataFormatFault>(new DataFormatFault 
					{ 
						Message = "Meta is null", 
						FaultType = "DataFormat", 
						Timestamp = DateTime.UtcNow,
						FieldName = "meta",
						InvalidValue = "null"
					});

				// Validiramo metapodatke
				if (string.IsNullOrWhiteSpace(meta.ParticipantId))
					throw new FaultException<ValidationFault>(new ValidationFault 
					{ 
						Message = "ParticipantId cannot be empty", 
						FaultType = "Validation", 
						Timestamp = DateTime.UtcNow,
						ValidationRule = "ParticipantId required"
					});

				if (string.IsNullOrWhiteSpace(meta.FileName))
					throw new FaultException<ValidationFault>(new ValidationFault 
					{ 
						Message = "FileName cannot be empty", 
						FaultType = "Validation", 
						Timestamp = DateTime.UtcNow,
						ValidationRule = "FileName required"
					});

				if (meta.TotalRows <= 0)
					throw new FaultException<ValidationFault>(new ValidationFault 
					{ 
						Message = "TotalRows must be positive", 
						FaultType = "Validation", 
						Timestamp = DateTime.UtcNow,
						ValidationRule = "TotalRows > 0",
						ActualValue = meta.TotalRows
					});

				try
				{
					currentParticipantId = meta.ParticipantId;
					
					// Kreiramo folder sa strukturom: Data/ParticipantId/YYYY-MM-DD/
					string dateDir = DateTime.Now.ToString("yyyy-MM-dd");
					currentSessionDirectory = Path.Combine(storageRoot, currentParticipantId, dateDir);
					Directory.CreateDirectory(currentSessionDirectory);

					// Kreiramo session.csv
					sessionStream = new FileStream(Path.Combine(currentSessionDirectory, "session.csv"), FileMode.Create, FileAccess.Write, FileShare.Read);
					sessionWriter = new StreamWriter(sessionStream) { AutoFlush = true };

					// Kreiramo rejects.csv
					rejectsStream = new FileStream(Path.Combine(currentSessionDirectory, "rejects.csv"), FileMode.Create, FileAccess.Write, FileShare.Read);
					rejectsWriter = new StreamWriter(rejectsStream) { AutoFlush = true };

					// Upisujemo headere
					sessionWriter.WriteLine("Timestamp,AF3,T7,Pz,T8,AF4,Attention,Engagement,Excitement,Interest,Relaxation,Stress,Battery,ContactQuality,SlideIndex,SetIndex,RowIndex");
					sessionWriter.Flush(); // Forsiramo upis headera
                    rejectsWriter.WriteLine("Timestamp,Reason,RawLine");
					rejectsWriter.Flush(); 

					previousSample = null;
					samplesReceived = 0;

					Console.WriteLine($"Files created:");
					Console.WriteLine($"  Session: {Path.Combine(currentSessionDirectory, "session.csv")}");
					Console.WriteLine($"  Rejects: {Path.Combine(currentSessionDirectory, "rejects.csv")}");
					
					OnTransferStarted?.Invoke(this, $"Participant: {currentParticipantId}\nFile: {meta.FileName}\nExpected rows: {meta.TotalRows}\nStorage: {currentSessionDirectory}");
					Console.WriteLine($"Session initialized for Participant {currentParticipantId} - Expected {meta.TotalRows} rows");
					return new Ack { Success = true, Message = "Session started", Status = "IN_PROGRESS" };
				}
				catch (FaultException)
				{
					throw;
				}
				catch (Exception ex)
				{
					throw new FaultException<DataFormatFault>(new DataFormatFault
					{
						Message = $"Session initialization error: {ex.Message}",
						FaultType = "DataFormat",
						Timestamp = DateTime.UtcNow,
						FieldName = "SessionInit",
						InvalidValue = ex.Message
					});
				}
			}
		}

		public Ack PushSample(EegSample sample)
		{
			lock (lockObject)
			{
				if (sessionWriter == null)
				{
					throw new FaultException<ValidationFault>(new ValidationFault 
					{ 
						Message = "Session not started", 
						FaultType = "Validation", 
						Timestamp = DateTime.UtcNow,
						ValidationRule = "StartSession must be called first"
					});
				}

				// Validiramo sample
				ValidateEegSample(sample);

                    // Proveramo kvalitet podataka (baterija, kontakt)
                    CheckDataQualityWarnings(sample);

				// Analitika I(stress/relaxation spikes)
				CheckAnalytics(sample);

                    // Kontinuitet timestamp-a
                    CheckTimestampContinuity(sample);

				// Provera za RowIndex
				CheckRowIndexContinuity(sample);

                    //Upisujemo
                    try
                    {
						string csvLine = string.Join(",",
							sample.Timestamp.ToString("O"),
							sample.AF3.ToString(CultureInfo.InvariantCulture),
							sample.T7.ToString(CultureInfo.InvariantCulture),
							sample.Pz.ToString(CultureInfo.InvariantCulture),
							sample.T8.ToString(CultureInfo.InvariantCulture),
							sample.AF4.ToString(CultureInfo.InvariantCulture),
							sample.Attention.ToString(CultureInfo.InvariantCulture),
							sample.Engagement.ToString(CultureInfo.InvariantCulture),
							sample.Excitement.ToString(CultureInfo.InvariantCulture),
							sample.Interest.ToString(CultureInfo.InvariantCulture),
							sample.Relaxation.ToString(CultureInfo.InvariantCulture),
							sample.Stress.ToString(CultureInfo.InvariantCulture),
							sample.Battery.ToString(CultureInfo.InvariantCulture),
							sample.ContactQuality.ToString(CultureInfo.InvariantCulture),
							sample.SlideIndex.ToString(CultureInfo.InvariantCulture),
							sample.SetIndex.ToString(CultureInfo.InvariantCulture),
							sample.RowIndex.ToString(CultureInfo.InvariantCulture));
						
						sessionWriter.WriteLine(csvLine);
						sessionWriter.Flush(); // Forsiramo upis 

                        samplesReceived++;
						previousSample = sample;

						if (samplesReceived <= 3)
						{
							Console.WriteLine($"Sample {samplesReceived} primljen - Red {sample.RowIndex}, Stress: {sample.Stress:F2}, Battery: {sample.Battery}%");
							Console.WriteLine($"Upisano u session.csv: Red {sample.RowIndex}");
						}
						else if (samplesReceived % 25 == 0)
						{
							Console.WriteLine($"Progress: {samplesReceived} samplovi procesirani za Participant {currentParticipantId}");
						}

						OnSampleReceived?.Invoke(this, $"Sample {samplesReceived}");
						return new Ack { Success = true, Message = "Sample accepted", Status = "IN_PROGRESS" };
					}
					catch (FaultException)
					{
						throw;
					}
					catch (Exception ioex)
					{
						string errorMsg = $"WriteError: {ioex.Message}";
						rejectsWriter?.WriteLine($"{DateTime.UtcNow:O},{errorMsg},{SerializeEegSample(sample)}");
						throw new FaultException<DataFormatFault>(new DataFormatFault 
						{ 
							Message = errorMsg, 
							FaultType = "DataFormat", 
							Timestamp = DateTime.UtcNow,
							FieldName = "FileWrite",
							InvalidValue = ioex.Message
						});
					}
			}
		}

		public Ack EndSession()
		{
			lock (lockObject)
			{
				if (sessionWriter == null)
					throw new FaultException<ValidationFault>(new ValidationFault 
					{ 
						Message = "No active session", 
						FaultType = "Validation", 
						Timestamp = DateTime.UtcNow,
						ValidationRule = "Session must be started before ending"
					});

				string finalPath = Path.Combine(currentSessionDirectory, "session.csv");
				// Capture values before Dispose resets them
				var participantId = currentParticipantId;
				var totalSamples = samplesReceived;
				Dispose();
				OnTransferCompleted?.Invoke(this, $"Participant {participantId} completed - Total samples: {totalSamples}");
				Console.WriteLine($"Zavrsena sesija za Participant {participantId} - Ukupno samplova: {totalSamples}");
				Console.WriteLine($"Sesija sacuvana u : {finalPath}");
				return new Ack { Success = true, Message = "Session completed", Status = "COMPLETED" };
			}
		}

		private static string SerializeEegSample(EegSample s)
		{
			if (s == null) return "<null>";
			return $"{s.Timestamp:O},{s.AF3},{s.T7},{s.Pz},{s.T8},{s.AF4},{s.Attention},{s.Engagement},{s.Excitement},{s.Interest},{s.Relaxation},{s.Stress},{s.Battery},{s.ContactQuality},{s.SlideIndex},{s.SetIndex},{s.RowIndex}";
		}

		private void ValidateEegSample(EegSample sample)
		{
			if (sample == null)
				throw new FaultException<DataFormatFault>(new DataFormatFault 
				{ 
					Message = "Sample is null", 
					FaultType = "DataFormat", 
					Timestamp = DateTime.UtcNow,
					FieldName = "sample",
					InvalidValue = "null"
				});

            // Validacija timestamp-a
            if (sample.Timestamp == default(DateTime))
				throw new FaultException<DataFormatFault>(new DataFormatFault 
				{ 
					Message = "Invalid timestamp", 
					FaultType = "DataFormat", 
					Timestamp = DateTime.UtcNow,
					FieldName = "Timestamp",
					InvalidValue = sample.Timestamp.ToString()
				});

            // Validacija EEG kanala
            ValidateEegChannel(sample.AF3, "AF3");
			ValidateEegChannel(sample.T7, "T7");
			ValidateEegChannel(sample.Pz, "Pz");
			ValidateEegChannel(sample.T8, "T8");
			ValidateEegChannel(sample.AF4, "AF4");

			// Validacija kognitivnih metrika
			ValidateMetric(sample.Attention, "Attention", 0, 1);
			ValidateMetric(sample.Engagement, "Engagement", 0, 1);
			ValidateMetric(sample.Excitement, "Excitement", 0, 1);
			ValidateMetric(sample.Interest, "Interest", 0, 1);
			ValidateMetric(sample.Relaxation, "Relaxation", 0, 1);
			ValidateMetric(sample.Stress, "Stress", 0, 1);

            // Validacija metapodataka
            if (sample.Battery < 0 || sample.Battery > 100)
				throw new FaultException<ValidationFault>(new ValidationFault 
				{ 
					Message = $"Battery value out of range: {sample.Battery}", 
					FaultType = "Validation", 
					Timestamp = DateTime.UtcNow,
					ValidationRule = "Battery 0-100",
					ExpectedMin = 0,
					ExpectedMax = 100,
					ActualValue = sample.Battery
				});

			if (sample.ContactQuality < 0 || sample.ContactQuality > 100)
				throw new FaultException<ValidationFault>(new ValidationFault 
				{ 
					Message = $"ContactQuality value out of range: {sample.ContactQuality}", 
					FaultType = "Validation", 
					Timestamp = DateTime.UtcNow,
					ValidationRule = "ContactQuality 0-100",
					ExpectedMin = 0,
					ExpectedMax = 100,
					ActualValue = sample.ContactQuality
				});

			// RowIndex > 0
			if (sample.RowIndex <= 0)
				throw new FaultException<ValidationFault>(new ValidationFault 
				{ 
					Message = $"RowIndex must be positive: {sample.RowIndex}", 
					FaultType = "Validation", 
					Timestamp = DateTime.UtcNow,
					ValidationRule = "RowIndex > 0",
					ExpectedMin = 1,
					ActualValue = sample.RowIndex
				});
		}

		private void ValidateEegChannel(double value, string channelName)
		{
			if (double.IsNaN(value) || double.IsInfinity(value))
				throw new FaultException<DataFormatFault>(new DataFormatFault 
				{ 
					Message = $"Invalid EEG channel value: {channelName} = {value}", 
					FaultType = "DataFormat", 
					Timestamp = DateTime.UtcNow,
					FieldName = channelName,
					InvalidValue = value.ToString()
				});
		}

		private void ValidateMetric(double value, string metricName, double min, double max)
		{
			if (double.IsNaN(value) || double.IsInfinity(value))
				throw new FaultException<DataFormatFault>(new DataFormatFault 
				{ 
					Message = $"Invalid metric value: {metricName} = {value}", 
					FaultType = "DataFormat", 
					Timestamp = DateTime.UtcNow,
					FieldName = metricName,
					InvalidValue = value.ToString()
				});

			if (value < min || value > max)
				throw new FaultException<ValidationFault>(new ValidationFault 
				{ 
					Message = $"Metric out of range: {metricName} = {value}", 
					FaultType = "Validation", 
					Timestamp = DateTime.UtcNow,
					ValidationRule = $"{metricName} {min}-{max}",
					ExpectedMin = min,
					ExpectedMax = max,
					ActualValue = value
				});
		}

		private void CheckDataQualityWarnings(EegSample sample)
		{
            // Baterija
            if (sample.Battery < EegConfiguration.BatteryLowThreshold)
			{
				string message = $"LOW BATTERY DETECTED\nParticipant: {currentParticipantId}, Row: {sample.RowIndex}\nBattery Level: {sample.Battery}% (Threshold: {EegConfiguration.BatteryLowThreshold}%)";
				OnWarningRaised?.Invoke(this, message);
				rejectsWriter?.WriteLine($"{sample.Timestamp:O},LowBatteryWarning,{SerializeEegSample(sample)}");
			}

			// Kontakt
			if (sample.ContactQuality < EegConfiguration.ContactQualityMin)
			{
				string message = $"POOR ELECTRODE CONTACT\nParticipant: {currentParticipantId}, Row: {sample.RowIndex}\nContact Quality: {sample.ContactQuality} (Minimum: {EegConfiguration.ContactQualityMin})";
				OnWarningRaised?.Invoke(this, message);
				rejectsWriter?.WriteLine($"{sample.Timestamp:O},PoorContactWarning,{SerializeEegSample(sample)}");
			}
		}

		private void CheckAnalytics(EegSample sample)
		{
			if (previousSample != null)
			{
				// Stress spike
				double deltaStress = sample.Stress - previousSample.Stress;
				if (Math.Abs(deltaStress) > EegConfiguration.StressSpikeThreshold)
				{
					string direction = deltaStress > 0 ? "INCREASE" : "DECREASE";
					string message = $"STRESS LEVEL SPIKE DETECTED\nParticipant: {currentParticipantId}, Row: {sample.RowIndex}\nChange: {deltaStress:F3} ({direction})\nThreshold: {EegConfiguration.StressSpikeThreshold:F3}\nBefore: {previousSample.Stress:F3}, After: {sample.Stress:F3}";
					OnWarningRaised?.Invoke(this, message);
					rejectsWriter?.WriteLine($"{sample.Timestamp:O},StressSpike,{SerializeEegSample(sample)}");
				}

				// Relaxation spike
				double deltaRelaxation = sample.Relaxation - previousSample.Relaxation;
				if (Math.Abs(deltaRelaxation) > EegConfiguration.RelaxationSpikeThreshold)
				{
					string direction = deltaRelaxation > 0 ? "INCREASE" : "DECREASE";
					string message = $"RELAXATION LEVEL SPIKE DETECTED\nParticipant: {currentParticipantId}, Row: {sample.RowIndex}\nChange: {deltaRelaxation:F3} ({direction})\nThreshold: {EegConfiguration.RelaxationSpikeThreshold:F3}\nBefore: {previousSample.Relaxation:F3}, After: {sample.Relaxation:F3}";
					OnWarningRaised?.Invoke(this, message);
					rejectsWriter?.WriteLine($"{sample.Timestamp:O},RelaxationSpike,{SerializeEegSample(sample)}");
				}
			}
		}

		private void CheckTimestampContinuity(EegSample sample)
		{
			if (previousSample != null)
			{
				var timeDiff = sample.Timestamp - previousSample.Timestamp;
				if (Math.Abs(timeDiff.TotalMilliseconds) > EegConfiguration.TimestampSkewMaxMs)
				{
					string message = $"TIMESTAMP CONTINUITY WARNING\nParticipant: {currentParticipantId}, Row: {sample.RowIndex}\nTime Gap: {timeDiff.TotalMilliseconds:F0}ms (Max: {EegConfiguration.TimestampSkewMaxMs}ms)";
					OnWarningRaised?.Invoke(this, message);
					rejectsWriter?.WriteLine($"{sample.Timestamp:O},TimeSkewWarning,{SerializeEegSample(sample)}");
				}
			}
		}

		private void CheckRowIndexContinuity(EegSample sample)
		{
			if (previousSample != null)
			{
				if (sample.RowIndex <= previousSample.RowIndex)
				{
					string message = $"ROW INDEX SEQUENCE ERROR\nParticipant: {currentParticipantId}\nCurrent Row: {sample.RowIndex}, Previous Row: {previousSample.RowIndex}\nExpected: monotonic increase";
					OnWarningRaised?.Invoke(this, message);
					rejectsWriter?.WriteLine($"{sample.Timestamp:O},RowIndexError,{SerializeEegSample(sample)}");
				}
			}
		}

		public void Dispose() // Cistimo resurse
        {
			lock (lockObject)
			{
				try { sessionWriter?.Flush(); sessionWriter?.Dispose(); } catch { }
				try { sessionStream?.Dispose(); } catch { }
				try { rejectsWriter?.Flush(); rejectsWriter?.Dispose(); } catch { }
				try { rejectsStream?.Dispose(); } catch { }
				sessionWriter = null; sessionStream = null; rejectsWriter = null; rejectsStream = null;
				currentParticipantId = null;
				currentSessionDirectory = null;
				previousSample = null;
				samplesReceived = 0;
			}
		}
	}
}


