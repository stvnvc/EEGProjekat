using Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using System.IO;

namespace Client
{
    public class KlijentProgram
    {
        static void Main(string[] args)
        {
            //ChannelFactory za klijentsku stranu
            ChannelFactory<IEegService> eegFactory = null;
            IEegService eegProxy = null;
            
            try
            {
                eegFactory = new ChannelFactory<IEegService>("EegTcpEndpoint");
                eegProxy = eegFactory.CreateChannel();
                // Testiramo konekciju
                Console.WriteLine("Testiram konekciju do EEG servisa...");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Neuspesna konekcija sa serverom: {ex.Message}");
                Console.WriteLine("Proveriti da li je server aktivan na portu 9000");
                Console.ReadKey();
                return;
            }

            // Pocetak 
            Console.WriteLine("--- EEG Klijent za procesiranje---");
            Console.WriteLine("Unesi putanju do EEG direktorijuma ili do specificnog .CSV fajla: ");
            Console.WriteLine("(Enter = automatska pretraga fajlova)");
            string path = Console.ReadLine();
            
            List<string> eegFiles = new List<string>();
            
            if (string.IsNullOrWhiteSpace(path))
            {
                // Pretrazimo automatski
                eegFiles = FindEegFiles();
            }
            else if (Directory.Exists(path))
            {
                // Pretrazimo u datom direktorijumu
                eegFiles = FindEegFilesInDirectory(path);
            }
            else if (File.Exists(path) && path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            {
                // cela putanja do fajla
                eegFiles.Add(path);
            }
            else
            {
                Console.WriteLine("Putanja nije pronadjena ili fajl/direktorijum ne postoji.");
                Console.ReadKey();
                return;
            }

            if (eegFiles.Count == 0)
            {
                Console.WriteLine("Nisu pronadjeni EEG .CSV fajlovi. Ocekivana struktura: subject_X_results.csv");
                Console.ReadKey();
                return;
            }

            Console.WriteLine($"Found {eegFiles.Count} EEG fajl(ovi):");
            foreach (var file in eegFiles.Take(5)) // Printujemo prvih 5
            {
                Console.WriteLine($"  - {Path.GetFileName(file)}");
            }
            if (eegFiles.Count > 5)
                Console.WriteLine($"  ... i {eegFiles.Count - 5} drugih fajlova");

            // Limitarmo na 20 na osnovu specifikacije
            int maxFiles = Math.Min(20, eegFiles.Count);
            Console.WriteLine($"\nProcesiram prvih {maxFiles} fajlova...");

            try
            {
                // Svaki fajl redom prolazimo
                int totalSamplesProcessed = 0;
                int totalFilesProcessed = 0;

                int totalSamplesFailed = 0;
                int totalSamplesSuccessful = 0;

                for (int fileIndex = 0; fileIndex < maxFiles; fileIndex++)
                {
                string eegFile = eegFiles[fileIndex];
                Console.WriteLine($"\n--- Procesiramo fajl {fileIndex + 1}/{maxFiles}: {Path.GetFileName(eegFile)} ---");

                try
                {
                    string rejectsFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", 
                        $"rejects_client_{Path.GetFileNameWithoutExtension(eegFile)}_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
                    Directory.CreateDirectory(Path.GetDirectoryName(rejectsFile));

                    using (var reader = new CsvReader(eegFile, rejectsFile))
                    {
                        var meta = reader.GetSessionMeta();
                        Console.WriteLine($"Participant: {meta.ParticipantId}, Ocekivanih redova: {meta.TotalRows}");

                        // Pocinjemo session za svaki fajl
                        var ack = eegProxy.StartSession(meta);
                        Console.WriteLine($"Pocetak sesije: {ack.Status} - {ack.Message}");
                        if (!ack.Success)
                        {
                            Console.WriteLine($"Greska pri pokretanju sesije: {ack.Message}");
                            continue;
                        }

                        int successful = 0;
                        int failed = 0;
                        int sent = 0;
                        const int maxSamplesPerFile = 100; // Limit
                
                        Console.WriteLine("Slanje EEG samplova...");
                        Console.WriteLine("Gledaj ALERT-ove na Serveru! ");
                
                        while (sent < maxSamplesPerFile && reader.TryReadNext(out var sample))
                        {
                            try
                            {
                                var resp = eegProxy.PushSample(sample);
                                sent++;
                                if (resp.Success)
                                    successful++;
                                else
                                {
                                    failed++;
                                    if (failed <= 3)
                                    {
                                        Console.WriteLine($"\n Server je odbio sampl: {resp.Message}");
                                    }
                                }
                        
                                if (sent % 25 == 0)
                                Console.Write($"\rPoslato: {sent}, Uspesno: {successful}, Neuspesno: {failed}");
                            }
                            catch (FaultException<ValidationFault> ex)
                            {
                                failed++;
                                Console.WriteLine($"\n  Validation error: {ex.Detail.Message} (Pravilo: {ex.Detail.ValidationRule})");
                            }
                            catch (FaultException<DataFormatFault> ex)
                            {
                                failed++;
                                Console.WriteLine($"\n  Data format error: {ex.Detail.Message} (Polje: {ex.Detail.FieldName})");
                            }
                        }

                        Console.WriteLine($"\nStatistika obrade fajlova:");
                        Console.WriteLine($"  CSV parsirano: Prihvaceno={reader.AcceptedCount}, Odbijeno={reader.RejectedCount}");
                        Console.WriteLine($"  Server: Poslato={sent}, Uspesno={successful}, Neuspesno={failed}");

                        // Kraj
                        var endAck = eegProxy.EndSession();
                        Console.WriteLine($"Kraj sesije: {endAck.Status} - {endAck.Message}");

                        totalFilesProcessed++;
                        totalSamplesProcessed += sent;
                        totalSamplesSuccessful += successful;
                        totalSamplesFailed += failed;
                    }
            }
            catch (Exception ex)
                {
                Console.WriteLine($"  Error pri procesiranju fajla {Path.GetFileName(eegFile)}: {ex.Message}");
                }
            }

                Console.WriteLine($"\n--- KRAJ ---");
                Console.WriteLine($"Procesirano fajlova: {totalFilesProcessed}/{maxFiles}");
                Console.WriteLine($"Ukupno uzoraka: Procesirano={totalSamplesProcessed}, Uspesno={totalSamplesSuccessful}, Neuspesno={totalSamplesFailed}");
                Console.WriteLine($"Procenat uspeha: {(totalSamplesProcessed > 0 ? (totalSamplesSuccessful * 100.0 / totalSamplesProcessed):0):F1}%");
            }
            finally
            {
                try
                {
                    if (eegProxy is ICommunicationObject commObj)
                        commObj.Close();
                    eegFactory?.Close();
                }
                catch { }
            }

            Console.WriteLine("\nPritisnite bilo koje dugme za kraj...");
            Console.ReadKey();
        }

        static List<string> FindEegFiles()
        {
            var files = new List<string>();

            // Pretrazi u ovim direktorijumima
            string[] searchPaths = {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "EEG"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "Client", "Data"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "EEG"),
                "EEG",
                "Data"
            };

            foreach (string searchPath in searchPaths)
            {
                if (Directory.Exists(searchPath))
                {
                    files.AddRange(FindEegFilesInDirectory(searchPath));
                    if (files.Count > 0) break; // Nasli smo fajlove, ne trazimo dalje
                }
            }

            return files;
        }

        static List<string> FindEegFilesInDirectory(string directory)
        {
            var files = new List<string>();
            
            try
            {
                // subject_X_results.csv obrazac
                var subjectFiles = Directory.GetFiles(directory, "subject_*_results.csv", SearchOption.AllDirectories);
                files.AddRange(subjectFiles);

                // Gledamo bilo koji CSV fajl (sem rejctovanih)
                if (files.Count == 0)
                {
                    var csvFiles = Directory.GetFiles(directory, "*.csv", SearchOption.AllDirectories)
                        .Where(f => !Path.GetFileName(f).StartsWith("rejects_", StringComparison.OrdinalIgnoreCase))
                        .ToArray();
                    files.AddRange(csvFiles);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Greska pri pretrazi direktorijuma {directory}: {ex.Message}");
            }

            return files;
        }
    }
}
