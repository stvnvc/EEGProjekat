using System;
using System.ServiceModel;

namespace Server
{
    public class ServerProgram
    {
        static void Main(string[] args)
        {
            try
            {
                using (ServiceHost host = new ServiceHost(typeof(EegService)))
                {
                    host.Open();

                    Console.WriteLine();
                    Console.WriteLine("-----------------------------------------");
                    Console.WriteLine("    EEG SERVIS");
                    Console.WriteLine("-----------------------------------------");
                    Console.WriteLine();
                    Console.WriteLine($"Adresa: {host.BaseAddresses[0]}");
                    Console.WriteLine("Status: READY - Cekamo konekciju od klijenta");
                    Console.WriteLine();
                    Console.WriteLine("Pritisni bilo koje dugme za izlaz");
                    Console.WriteLine("-----------------------------------------");
                    Console.ReadKey();

                    host.Close();
                }
                Console.WriteLine();
                Console.WriteLine("EEG Servis je zaustavljen.");
            }
            catch (Exception ex)
            {
                Console.WriteLine();
                Console.WriteLine("--- GRESKA SERVISA ---");
                Console.WriteLine($"Error: {ex.Message}");
                Console.WriteLine("Proveri da se port 9000 ne koristi u drugoj aplikaciji!");
                Console.WriteLine();
            }
            
            Console.WriteLine("Pritisnite bilo koje dugme za kraj...");
            Console.ReadKey();
        }
    }
}
