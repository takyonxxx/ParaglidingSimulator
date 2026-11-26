using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;

namespace ParaglidingSim.EditorTools
{
    /// <summary>
    /// Derleme sonuçlarını Logs/CompileReport.txt dosyasına yazar. Kendi asmdef'inde olduğu için
    /// oyun kodunda derleme hatası olsa bile çalışır; hataları editörü açmadan okumayı sağlar.
    /// </summary>
    [InitializeOnLoad]
    static class CompileReport
    {
        const string ReportPath = "Logs/CompileReport.txt";
        const string StatusPath = "Logs/CompileStatus.txt";

        static CompileReport()
        {
            CompilationPipeline.compilationStarted += OnStarted;
            CompilationPipeline.assemblyCompilationFinished += OnAssembly;
            CompilationPipeline.compilationFinished += OnFinished;
            WriteStatus("domain-loaded");
        }

        static void WriteStatus(string what)
        {
            try
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllText(StatusPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + what
                    + " scriptCompilationFailed=" + EditorUtility.scriptCompilationFailed + "\n");
            }
            catch (Exception)
            {
            }
        }

        static void OnStarted(object context)
        {
            try
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllText(ReportPath, "compilation started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n");
            }
            catch (Exception)
            {
            }
        }

        static void OnAssembly(string assemblyPath, CompilerMessage[] messages)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                int errors = 0;
                for (int i = 0; i < messages.Length; i++)
                {
                    CompilerMessage m = messages[i];
                    if (m.type == CompilerMessageType.Error) errors++;
                    sb.Append(m.type == CompilerMessageType.Error ? "ERROR " : "warn  ");
                    sb.Append(m.file).Append('(').Append(m.line).Append("): ").Append(m.message).Append('\n');
                }
                File.AppendAllText(ReportPath, "assembly " + assemblyPath + " errors=" + errors + "\n" + sb);
            }
            catch (Exception)
            {
            }
        }

        static void OnFinished(object context)
        {
            try
            {
                File.AppendAllText(ReportPath, "compilation finished " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n");
            }
            catch (Exception)
            {
            }
            WriteStatus("compilation-finished");
        }
    }
}
