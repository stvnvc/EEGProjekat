using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Runtime.Serialization;

namespace Common
{
	[DataContract]
	public class EegSample //Red iz CSV
	{
		[DataMember]
		public DateTime Timestamp { get; set; }

		// EEG kanali
		[DataMember]
		public double AF3 { get; set; }

		[DataMember]
		public double T7 { get; set; }

		[DataMember]
		public double Pz { get; set; }

		[DataMember]
		public double T8 { get; set; }

		[DataMember]
		public double AF4 { get; set; }

		// Kognitivne metrike
		[DataMember]
		public double Attention { get; set; }

		[DataMember]
		public double Engagement { get; set; }

		[DataMember]
		public double Excitement { get; set; }

		[DataMember]
		public double Interest { get; set; }

		[DataMember]
		public double Relaxation { get; set; }

		[DataMember]
		public double Stress { get; set; }

		// Metapodaci
		[DataMember]
		public int Battery { get; set; }

		[DataMember]
		public int ContactQuality { get; set; }

		[DataMember]
		public int SlideIndex { get; set; }

		[DataMember]
		public int SetIndex { get; set; }

		[DataMember]
		public int RowIndex { get; set; }

		public static bool TryParseCsv(string csvLine, int rowIndex, out EegSample sample, out string error)
		{
			sample = null;
			error = string.Empty;
			if (string.IsNullOrWhiteSpace(csvLine))
			{
				error = "Empty line";
				return false;
			}

			// Sklanjamo navodnike
			string cleaned = csvLine.Replace("\"", "");
			string[] parts = cleaned.Split(',');

			var ci = CultureInfo.InvariantCulture;
			
			// Ocekivan red: Timestamp, AF3, T7, Pz, T8, AF4, Attention, Engagement, Excitement, Interest, Relaxation, Stress, Battery, ContactQuality, SlideIndex, SetIndex
			if (parts.Length < 16)
			{
				error = $"Insufficient columns - found {parts.Length}, expected 16";
				return false;
			}

			try
			{
				DateTime timestamp;
				if (!DateTime.TryParse(parts[0].Trim(), ci, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out timestamp))
				{
					error = $"Invalid timestamp format: {parts[0]}";
					return false;
				}

				// Parsiramo EEG kanale
				double af3 = double.Parse(parts[1].Trim(), NumberStyles.Float, ci);
				double t7 = double.Parse(parts[2].Trim(), NumberStyles.Float, ci);
				double pz = double.Parse(parts[3].Trim(), NumberStyles.Float, ci);
				double t8 = double.Parse(parts[4].Trim(), NumberStyles.Float, ci);
				double af4 = double.Parse(parts[5].Trim(), NumberStyles.Float, ci);

				// Parsiramo kognitivne metrike
				double attention = double.Parse(parts[6].Trim(), NumberStyles.Float, ci);
				double engagement = double.Parse(parts[7].Trim(), NumberStyles.Float, ci);
				double excitement = double.Parse(parts[8].Trim(), NumberStyles.Float, ci);
				double interest = double.Parse(parts[9].Trim(), NumberStyles.Float, ci);
				double relaxation = double.Parse(parts[10].Trim(), NumberStyles.Float, ci);
				double stress = double.Parse(parts[11].Trim(), NumberStyles.Float, ci);

				// Parsiramo metapodatke
				int battery = int.Parse(parts[12].Trim(), ci);
				int contactQuality = int.Parse(parts[13].Trim(), ci);
				int slideIndex = int.Parse(parts[14].Trim(), ci);
				int setIndex = int.Parse(parts[15].Trim(), ci);

				sample = new EegSample
				{
					Timestamp = timestamp,
					AF3 = af3,
					T7 = t7,
					Pz = pz,
					T8 = t8,
					AF4 = af4,
					Attention = attention,
					Engagement = engagement,
					Excitement = excitement,
					Interest = interest,
					Relaxation = relaxation,
					Stress = stress,
					Battery = battery,
					ContactQuality = contactQuality,
					SlideIndex = slideIndex,
					SetIndex = setIndex,
					RowIndex = rowIndex
				};
				return true;
			}
			catch (FormatException ex)
			{
				error = $"Parse error: {ex.Message}";
				return false;
			}
			catch (OverflowException ex)
			{
				error = $"Value overflow: {ex.Message}";
				return false;
			}
		}
	}
}


