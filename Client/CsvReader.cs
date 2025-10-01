using Common;
using System;
using System.IO;
using System.Text.RegularExpressions;

namespace Client
{
    //Nasledjujemo IDisposable da bismo mogli da oslobodimo resurse
    public class CsvReader : IDisposable
    {
        private readonly StreamReader reader;
        private readonly StreamWriter rejectWriter;
        private readonly string participantId;
        private readonly string fileName;
        private int rowIndex = 0;
        private int totalRows = 0;
        private bool headerSkipped = false;

        public int AcceptedCount { get; private set; }
        public int RejectedCount { get; private set; }
        public int TotalRows => totalRows;
        public string ParticipantId => participantId;
        public string FileName => fileName;

        public CsvReader(string csvFilePath, string rejectFilePath)
        {
            if (!File.Exists(csvFilePath))
                throw new FileNotFoundException($"CSV file not found: {csvFilePath}");

            // Izvuci ParticipantId iz imena fajla
            string fileNameOnly = Path.GetFileNameWithoutExtension(csvFilePath);
            var match = Regex.Match(fileNameOnly, @"subject_(\d+)");
            if (match.Success)
            {
                participantId = match.Groups[1].Value;
            }
            else
            {
                // Fallback: koristi ime fajla bez ekstenzije
                participantId = fileNameOnly;
            }

            fileName = Path.GetFileName(csvFilePath);

            reader = new StreamReader(csvFilePath);

            // Ako je potrebbno, kreiraj direktorijum za reject fajl
            Directory.CreateDirectory(Path.GetDirectoryName(rejectFilePath) ?? ".");
            rejectWriter = new StreamWriter(rejectFilePath, false) { AutoFlush = true };
            rejectWriter.WriteLine("RowIndex,Error,RawLine");

            // Broj linija u fajlu (osim headera)
            CountTotalRows(csvFilePath);
        }

        private void CountTotalRows(string csvFilePath)
        {
            using (var counter = new StreamReader(csvFilePath))
            {
                int lineCount = 0;
                while (counter.ReadLine() != null)
                    lineCount++;

                // Oduzmemo 1 za header 
                totalRows = Math.Max(0, lineCount - 1);
            }
        }

        public bool TryReadNext(out EegSample sample)
        {
            sample = null;

            while (true)
            {
                string line = reader.ReadLine();
                if (line == null)
                    return false; // EOF

                if (!headerSkipped)
                {
                    if (IsHeaderLine(line))
                    {
                        headerSkipped = true;
                        Console.WriteLine($"Skipping header: {line.Substring(0, Math.Min(50, line.Length))}...");
                        continue;
                    }
                    // Ako nema headera, oznacavamo da je header preskocen i nastavljamo sa obradom linije kao podataka
                    headerSkipped = true;
                }

                if (string.IsNullOrWhiteSpace(line))
                    continue;

                // Inkrementiramo rowIndex samo za stvarne podatke
                rowIndex++;

                // Parsiramo liniju
                if (EegSample.TryParseCsv(line, rowIndex, out sample, out string error))
                {
                    AcceptedCount++;
                    return true;
                }
                else
                {
                    // Logujemo rejection
                    RejectedCount++;
                    rejectWriter.WriteLine($"{rowIndex},{error.Replace(',', ';')},{line.Replace(',', ';')}");
                    
                    if (RejectedCount <= 5)
                    {
                        Console.WriteLine($"❌ Rejected row {rowIndex}: {error}");
                    }
                    
                    continue;
                }
            }
        }

        private bool IsHeaderLine(string line)
        {
            // Gledamo da li linija ima kljucne reci iz headera
            string lowerLine = line.ToLowerInvariant();
            return lowerLine.Contains("timestamp") || 
                   lowerLine.Contains("af3") ||
                   lowerLine.Contains("attention") ||
                   lowerLine.Contains("stress");
        }

        public EegMeta GetSessionMeta()
        {
            return new EegMeta
            {
                ParticipantId = participantId,
                FileName = fileName,
                TotalRows = totalRows,
                SchemaVersion = EegConfiguration.SchemaVersion,
                StartedAt = DateTime.UtcNow
            };
        }

        public void Dispose()
        {
            try { reader?.Dispose(); } catch { }
            try { rejectWriter?.Flush(); rejectWriter?.Dispose(); } catch { }
        }
    }
}
