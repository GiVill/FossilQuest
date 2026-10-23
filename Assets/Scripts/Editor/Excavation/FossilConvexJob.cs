using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace FossilAR.Editor
{
    public sealed class FossilConvexJob : IDisposable
    {
        readonly Process process;
        readonly string folder, output, jobsRoot;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly StringBuilder log=new StringBuilder();
        readonly object gate=new object();
        bool disposed;
        string stage="Avvio CoACD";
        public readonly string InputHash;
        public string Stage { get { lock(gate) return stage; } }
        public double Seconds=>clock.Elapsed.TotalSeconds;
        public bool Finished=>process.HasExited;
        public static string ProjectRoot=>Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        public static string DefaultPython=>Path.Combine(ProjectRoot,"Tools/Collision/.venv/Scripts/python.exe");

        public FossilConvexJob(FossilConvexRequest request,string python)
        {
            if(!File.Exists(python)) throw new FileNotFoundException("Python CoACD non trovato. Configura Tools/Collision/.venv oppure scegli l'eseguibile Python.",python);
            string worker=Path.Combine(ProjectRoot,"Tools/Collision/coacd_worker.py");
            if(!File.Exists(worker)) throw new FileNotFoundException("Worker CoACD non trovato.",worker);
            jobsRoot=Path.GetFullPath(Path.Combine(ProjectRoot,"Temp/ColliderJobs"));
            folder=Path.Combine(jobsRoot,Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            string input=Path.Combine(folder,"input.json"); output=Path.Combine(folder,"output.json");
            var bytes=new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(request));
            InputHash=Hash(bytes); File.WriteAllBytes(input,bytes);
            var start=new ProcessStartInfo {FileName=python,Arguments=Quote(worker)+" --input "+Quote(input)+" --output "+Quote(output),
                WorkingDirectory=ProjectRoot,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            start.EnvironmentVariables["PYTHONUTF8"]="1";
            start.EnvironmentVariables["OMP_NUM_THREADS"]="2";
            start.EnvironmentVariables["OPENBLAS_NUM_THREADS"]="2";
            start.EnvironmentVariables["FOSSIL_COACD_TRACE"]="1";
            process=new Process{StartInfo=start};
            process.OutputDataReceived+=Receive; process.ErrorDataReceived+=Receive;
            try
            {
                if(!process.Start()) throw new InvalidOperationException("Impossibile avviare CoACD.");
                process.BeginOutputReadLine(); process.BeginErrorReadLine();
            }
            catch { Dispose(); throw; }
        }
        void Receive(object sender,DataReceivedEventArgs args)
        {
            if(args.Data==null) return;
            lock(gate)
            {
                if(log.Length>50000) log.Remove(0,25000);
                log.AppendLine(args.Data);
                if(args.Data.StartsWith("FOSSIL_COACD_STAGE ",StringComparison.Ordinal)) stage=args.Data.Substring(19);
                else if(args.Data.Contains(" - Preprocess")) stage="Preparazione superficie";
                else if(args.Data.Contains(" - Decomposition")) stage="Suddivisione della forma";
                else if(args.Data.Contains(" - Merge")) stage="Riduzione del numero di volumi";
                else if(args.Data.Contains(" - Decimation") || args.Data.Contains(" - Simplify")) stage="Semplificazione dei volumi";
            }
        }
        public FossilConvexResult Complete()
        {
            if(!Finished) throw new InvalidOperationException("CoACD sta ancora lavorando.");
            process.WaitForExit();
            string json=File.Exists(output) ? File.ReadAllText(output) : null;
            if(json==null) throw new InvalidOperationException("CoACD terminato senza risultato (codice "+process.ExitCode+"). "+LogText());
            if(json.Length>32*1024*1024) throw new InvalidOperationException("Output CoACD troppo grande.");
            var result=JsonUtility.FromJson<FossilConvexResult>(json);
            File.WriteAllText(Path.Combine(jobsRoot,"last-report.json"),json,new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(jobsRoot,"last-worker.log"),LogText(),new UTF8Encoding(false));
            if(process.ExitCode!=0 || result==null || result.status!="ok")
                throw new InvalidOperationException(result?.error ?? "Errore del worker CoACD.");
            if(result.schema!="fossilar.convex.v1" || result.inputHash!=InputHash || result.backendVersion!="1.0.14")
                throw new InvalidOperationException("Il risultato CoACD non corrisponde alla richiesta o alla versione prevista.");
            return result;
        }
        string LogText() { lock(gate) return log.ToString(); }
        public void Dispose()
        {
            if(disposed) return; disposed=true;
            try { if(process!=null && !process.HasExited) { process.Kill(); process.WaitForExit(2000); } }
            catch(InvalidOperationException) { }
            catch(System.ComponentModel.Win32Exception) { }
            finally
            {
                process?.Dispose();
                if(folder!=null && Directory.Exists(folder))
                {
                    string absolute=Path.GetFullPath(folder);
                    if(absolute.StartsWith(jobsRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) &&
                        (File.GetAttributes(absolute)&FileAttributes.ReparsePoint)==0)
                    {
                        try { Directory.Delete(absolute,true); }
                        catch(IOException) { UnityEngine.Debug.LogWarning("File temporanei CoACD ancora occupati: "+absolute); }
                    }
                }
            }
        }
        static string Quote(string value)=>"\""+value.Replace("\"","\\\"")+"\"";
        public static string Hash(byte[] bytes)
        { using(var hash=SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant(); }
    }
}
