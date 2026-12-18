using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Valuzy.Sage.Diagnostic
{
    internal sealed class Inventory
    {
        internal readonly SortedSet<string> Versions = new SortedSet<string>(StringComparer.Ordinal);
        internal readonly SortedSet<string> Libraries = new SortedSet<string>(StringComparer.Ordinal);
        internal int Entries, RegistryErrors, ScanErrors;
        internal bool Limited;

        internal string Report()
        {
            var b = new StringBuilder();
            b.AppendLine("Valuzy Sage Diagnostic 0.1.0");
            b.AppendLine("Data UTC: " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
            b.AppendLine("Windows: " + Environment.OSVersion.Version);
            b.AppendLine("Sistema: " + (Environment.Is64BitOperatingSystem ? "64 bits" : "32 bits") + "; processo: " + (Environment.Is64BitProcess ? "64 bits" : "32 bits"));
            b.AppendLine("Entradas Sage 50c no registo (podem repetir-se): " + Entries);
            b.AppendLine("Versões declaradas (não confirmadas pelo Sage): " + (Versions.Count == 0 ? "não identificadas" : string.Join(", ", Versions)));
            b.AppendLine("Bibliotecas candidatas (não carregadas):");
            foreach (var lib in Libraries) b.AppendLine("- " + lib);
            if (Libraries.Count == 0) b.AppendLine("- nenhuma localizada no âmbito pesquisado");
            b.AppendLine("Erros de leitura do registo: " + RegistryErrors);
            b.AppendLine("Pastas/ficheiros inacessíveis ou ignorados: " + ScanErrors);
            b.AppendLine("Limite de pesquisa atingido: " + (Limited ? "sim" : "não"));
            b.AppendLine("API COM, edição/build exatos, licença, empresa, permissões e leitura de dados: NÃO TESTADOS.");
            b.AppendLine("Comunicação VPS: NÃO TESTADA (modo offline).");
            b.AppendLine("Conclusão: " + (Entries > 0 || Libraries.Count > 0 ? "indícios locais encontrados; compatibilidade por confirmar." : "sem indícios no âmbito pesquisado; resultado inconclusivo."));
            return b.ToString();
        }
    }

    internal static class Scanner
    {
        private static readonly Regex Product = new Regex(@"\bSage\s*50\s*(?:c\b|cloud\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex NumberVersion = new Regex(@"^[0-9]{1,5}(?:\.[0-9]{1,5}){0,4}\z", RegexOptions.CultureInvariant);
        private static readonly Regex Interop = new Regex(@"^(?:S50cAPI|GesAPIInterfaces)[0-9]{0,4}\.dll\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal static bool IsProduct(string value) => value != null && value.Length <= 256 && Product.IsMatch(value);
        internal static string VersionOnly(string value) => value != null && value.Length <= 32 && NumberVersion.IsMatch(value) ? value : null;
        internal static bool IsInterop(string name) => name != null && Interop.IsMatch(name);

        // Only fixed local drives; reject UNC, mapped network drives, drive roots and reparse points.
        internal static bool SafeLocalDirectory(string candidate, out string full)
        {
            full = null;
            if (string.IsNullOrWhiteSpace(candidate) || !Regex.IsMatch(candidate, @"^[A-Za-z]:[\\/]")) return false;
            try
            {
                string p = Path.GetFullPath(candidate);
                string root = Path.GetPathRoot(p);
                if (new DriveInfo(root).DriveType != DriveType.Fixed ||
                    string.Equals(p.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;
                var chain = new Stack<DirectoryInfo>();
                for (var dir = new DirectoryInfo(p); dir != null; dir = dir.Parent) chain.Push(dir);
                foreach (var dir in chain)
                {
                    var attr = dir.Attributes;
                    if ((attr & FileAttributes.Directory) == 0 || (attr & FileAttributes.ReparsePoint) != 0) return false;
                }
                full = p;
                return true;
            }
            catch (Exception ex) when (Expected(ex)) { return false; }
        }

        private static bool Expected(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException ||
            ex is ArgumentException || ex is NotSupportedException || ex is System.ComponentModel.Win32Exception;

        internal static Inventory Run(string selectedFolder)
        {
            var result = new Inventory();
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Do not inspect credentials, configuration files, company folders or SQL.
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                if (view == RegistryView.Registry64 && !Environment.Is64BitOperatingSystem) continue;
                try
                {
                    using (var registry = RegistryKey.OpenBaseKey(hive, view))
                    using (var uninstall = registry.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", false))
                    {
                        if (uninstall == null) continue;
                        foreach (var name in uninstall.GetSubKeyNames())
                        {
                            try
                            {
                                using (var entry = uninstall.OpenSubKey(name, false))
                                {
                                    if (entry == null || !IsProduct(entry.GetValue("DisplayName") as string)) continue;
                                    result.Entries++;
                                    var version = VersionOnly(entry.GetValue("DisplayVersion") as string);
                                    if (version != null) result.Versions.Add(version);
                                    var location = entry.GetValue("InstallLocation") as string;
                                    if (!string.IsNullOrWhiteSpace(location))
                                    {
                                        if (SafeLocalDirectory(location, out var full)) roots.Add(full);
                                        else result.ScanErrors++;
                                    }
                                }
                            }
                            catch (Exception ex) when (Expected(ex)) { result.RegistryErrors++; }
                        }
                    }
                }
                catch (Exception ex) when (Expected(ex)) { result.RegistryErrors++; }
            }
            if (!string.IsNullOrWhiteSpace(selectedFolder))
            {
                if (SafeLocalDirectory(selectedFolder, out var full)) roots.Add(full);
                else result.ScanErrors++;
            }
            ScanRoots(roots, result);
            return result;
        }

        internal static void ScanRoots(IEnumerable<string> roots, Inventory result)
        {
            int remaining = 4000, directories = 150;
            var todo = new Queue<Tuple<string, int>>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in roots.Take(20)) todo.Enqueue(Tuple.Create(root, 0));
            if (roots.Count() > 20) result.Limited = true;
            while (todo.Count > 0)
            {
                if (remaining <= 0 || directories-- <= 0) { result.Limited = true; break; }
                var item = todo.Dequeue();
                if (!SafeLocalDirectory(item.Item1, out var folder)) { result.ScanErrors++; continue; }
                if (!visited.Add(folder)) continue;
                try
                {
                    foreach (var path in Directory.EnumerateFileSystemEntries(folder))
                    {
                        if (remaining-- <= 0) { result.Limited = true; break; }
                        try
                        {
                            var attr = File.GetAttributes(path);
                            if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                            if ((attr & FileAttributes.Directory) != 0)
                            {
                                if (item.Item2 < 2) todo.Enqueue(Tuple.Create(path, item.Item2 + 1));
                                continue;
                            }
                            var name = Path.GetFileName(path);
                            if (!IsInterop(name)) continue;
                            // Read file version metadata only; never load or invoke any DLL.
                            var version = VersionOnly(FileVersionInfo.GetVersionInfo(path).FileVersion);
                            result.Libraries.Add(name + " | versão: " + (version ?? "não identificada"));
                        }
                        catch (Exception ex) when (Expected(ex)) { result.ScanErrors++; }
                    }
                }
                catch (Exception ex) when (Expected(ex)) { result.ScanErrors++; }
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--self-test") return SelfTest() ? 0 : 1;
            if (args.Length != 0) return 2;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new DiagnosticForm());
            return 0;
        }

        private static bool SelfTest()
        {
            var r = new Inventory();
            string report = r.Report();
            return Scanner.IsProduct("Sage 50c") && Scanner.IsProduct("Sage 50cloud") &&
                !Scanner.IsProduct("Sage X3") && !Scanner.IsProduct("Sage 50classified") &&
                Scanner.IsInterop("S50cAPI22.dll") && Scanner.IsInterop("GesAPIInterfaces22.dll") &&
                !Scanner.IsInterop("cliente.dll") && !Scanner.IsInterop(@"C:\private\S50cAPI22.dll") &&
                Scanner.VersionOnly("22.1.0") == "22.1.0" && Scanner.VersionOnly("22.1 cliente") == null &&
                !Scanner.SafeLocalDirectory(@"\\servidor\partilha", out _) &&
                !Scanner.SafeLocalDirectory(@"\\?\C:\", out _) &&
                !Scanner.SafeLocalDirectory(@"C:relativo", out _) &&
                report.Contains("NÃO TESTADOS") && report.Contains("inconclusivo") &&
                !report.Contains("compatibilidade confirmada") && FixtureTest();
        }

        // Exercita uma pesquisa real em ficheiros de teste próprios. Sem registo, Sage ou rede.
        private static bool FixtureTest()
        {
            var root = Path.Combine(Path.GetTempPath(), "valuzy-sage-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                if (!Scanner.SafeLocalDirectory(Path.GetTempPath(), out _)) return false;
                Directory.CreateDirectory(root);
                var level2 = Directory.CreateDirectory(Path.Combine(root, "nivel1", "nivel2")).FullName;
                var level3 = Directory.CreateDirectory(Path.Combine(level2, "nivel3")).FullName;
                var executable = typeof(Program).Assembly.Location;
                // Copies of our own executable, renamed for metadata-only inspection.
                File.Copy(executable, Path.Combine(root, "S50cAPI22.dll"));
                File.Copy(executable, Path.Combine(level2, "GesAPIInterfaces22.dll"));
                File.Copy(executable, Path.Combine(level3, "S50cAPI9999.dll"));
                File.WriteAllText(Path.Combine(root, "cliente-ficticio.txt"), "NAO_INCLUIR_NO_RELATORIO");
                var inventory = new Inventory();
                Scanner.ScanRoots(new[] { root }, inventory);
                var report = inventory.Report();
                return inventory.Libraries.Count == 2 &&
                    inventory.Libraries.Any(x => x.StartsWith("S50cAPI22.dll |", StringComparison.Ordinal)) &&
                    inventory.Libraries.Any(x => x.StartsWith("GesAPIInterfaces22.dll |", StringComparison.Ordinal)) &&
                    inventory.ScanErrors == 0 && !inventory.Limited &&
                    !report.Contains(root) && !report.Contains("S50cAPI9999") &&
                    !report.Contains("cliente-ficticio") && !report.Contains("NAO_INCLUIR_NO_RELATORIO");
            }
            catch (Exception) { return false; }
            finally
            {
                // Remove only this self-test's unique temporary fixture.
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }

    internal sealed class DiagnosticForm : Form
    {
        private readonly TextBox report = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill };
        private readonly Button start = new Button { Text = "Iniciar diagnóstico", AutoSize = true };
        private readonly Button choose = new Button { Text = "Pasta Sage (opcional)", AutoSize = true };
        private readonly Button save = new Button { Text = "Guardar relatório", AutoSize = true, Enabled = false };
        private readonly Label status = new Label { AutoSize = true, Text = "Pesquisa local. Nenhum dado é enviado." };
        private string folder;
        private string output;

        internal DiagnosticForm()
        {
            Text = "Valuzy Sage Diagnostic — 0.1";
            ClientSize = new Size(800, 490);
            MinimumSize = new Size(630, 400);
            Font = new Font("Segoe UI", 10);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            buttons.Controls.AddRange(new Control[] { start, choose, save });
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 4 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { Text = "Diagnóstico de instalação Sage 50c", AutoSize = true, Font = new Font("Segoe UI", 16, FontStyle.Bold) });
            layout.Controls.Add(buttons);
            layout.Controls.Add(report);
            layout.Controls.Add(status);
            Controls.Add(layout);

            choose.Click += (s, e) =>
            {
                using (var dialog = new FolderBrowserDialog { Description = "Escolher apenas a pasta de instalação do Sage (disco local)", ShowNewFolderButton = false })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    if (Scanner.SafeLocalDirectory(dialog.SelectedPath, out var full))
                    {
                        folder = full;
                        status.Text = "Pasta local selecionada; não será incluída no relatório.";
                    }
                    else status.Text = "Pasta recusada. Escolha uma pasta local válida, sem ligações.";
                }
            };
            start.Click += async (s, e) =>
            {
                start.Enabled = choose.Enabled = save.Enabled = false;
                output = null;
                report.Clear();
                status.Text = "A pesquisar o registo e bibliotecas locais...";
                try
                {
                    var result = await Task.Run(() => Scanner.Run(folder));
                    output = result.Report();
                    report.Text = output;
                    save.Enabled = true;
                    status.Text = "Diagnóstico concluído. A compatibilidade da API ainda não foi testada.";
                }
                catch (Exception) { status.Text = "Diagnóstico interrompido. Não foi gerado relatório."; }
                finally { start.Enabled = choose.Enabled = true; }
            };
            save.Click += (s, e) =>
            {
                if (output == null) return;
                using (var dialog = new SaveFileDialog { Filter = "Relatório de texto (*.txt)|*.txt", FileName = "valuzy-sage-diagnostic.txt", OverwritePrompt = false })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        // Require a fixed, non-reparse parent and create only a new file.
                        if (!Scanner.SafeLocalDirectory(Path.GetDirectoryName(dialog.FileName), out var parent))
                            throw new IOException();
                        string target = Path.Combine(parent, Path.GetFileName(dialog.FileName));
                        using (var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        using (var writer = new StreamWriter(file, new UTF8Encoding(false))) writer.Write(output);
                        status.Text = "Relatório guardado. Revê o conteúdo antes de o partilhar.";
                    }
                    catch (Exception) { status.Text = "Não foi possível guardar. Escolhe uma pasta local e um nome ainda não utilizado."; }
                }
            };
        }
    }
}
