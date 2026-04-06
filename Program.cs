using iText.Kernel.Pdf;
using iText.Kernel.Utils;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

class Program
{
    // ─── Enums / Commands ────────────────────────────────────────────────────────

    enum Command { Download, Clean, Track, AddComment, Quit, Unknown, ReDownload, Solve }

    static Command ParseCommand(string input) => input.Trim().ToLower() switch
    {
        "download" or "d" => Command.Download,
        "clean" or "c" => Command.Clean,
        "track" or "t" => Command.Track,
        "comment" or "cm" => Command.AddComment,
        "quit" or "q" => Command.Quit,
        "redownload" or "r" => Command.ReDownload,
        "solve" or "s" => Command.Solve,
        _ => Command.Unknown
    };

    // ─── Entry point ─────────────────────────────────────────────────────────────

    static async Task Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        while (true)
        {
            PrintMenu();
            Console.Write("  > ");
            string? raw = Console.ReadLine();
            if (raw == null) break;

            switch (ParseCommand(raw))
            {
                case Command.Download: await RunDownload(); break;
                case Command.Clean: RunClean(); break;
                case Command.Track: RunTrack(); break;
                case Command.AddComment: RunAddComment(); break;
                case Command.ReDownload: await RunRedownload(); break;
                case Command.Solve: RunSolve(); break;
                case Command.Quit: return;
                default:
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("  Unknown command. Try again.");
                    Console.ResetColor();
                    break;
            }
        }
    }

    static void PrintMenu()
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("\n╔══════════════════════════════════════════╗");
        Console.WriteLine("║         Cambridge Past Papers            ║");
        Console.WriteLine("╠══════════════════════════════════════════╣");
        Console.WriteLine("║  [D]  Download papers                    ║");
        Console.WriteLine("║  [C]  Clean PDFs (remove blank pages)    ║");
        Console.WriteLine("║  [T]  Track progress for a subject       ║");
        Console.WriteLine("║  [CM] Add/edit a comment on a paper      ║");
        Console.WriteLine("║  [S]  Solve a paper                      ║");
        Console.WriteLine("║  [R]  Redownload all existing papers     ║");
        Console.WriteLine("║  [Q]  Quit                               ║");
        Console.WriteLine("╚══════════════════════════════════════════╝");
        Console.ResetColor();
    }

    // ─── Comments ────────────────────────────────────────────────────────────────

    record PaperComment(string Code, string FileName, string Comment, DateTime LastUpdated);

    const string CommentsPath = "Papers\\comments.json";

    static Dictionary<string, PaperComment> LoadComments()
    {
        if (!File.Exists(CommentsPath)) return new();
        return JsonSerializer.Deserialize<Dictionary<string, PaperComment>>(
            File.ReadAllText(CommentsPath)) ?? new();
    }

    static void SaveComments(Dictionary<string, PaperComment> comments)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CommentsPath)!);
        File.WriteAllText(CommentsPath,
            JsonSerializer.Serialize(comments, new JsonSerializerOptions { WriteIndented = true }));
    }

    static string CommentKey(string code, string fileName) => $"{code}|{fileName}";

    static void RunAddComment()
    {
        Console.Write("  Subject code: ");
        string code = Console.ReadLine()?.Trim() ?? "";
        Console.Write("  Filename (e.g. 9231_w23_qp_13.pdf): ");
        string fileName = Console.ReadLine()?.Trim() ?? "";
        if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(fileName)) return;
        AddComment(code, fileName);
    }

    static void AddComment(string code, string fileName)
    {
        var comments = LoadComments();
        string key = CommentKey(code, fileName);

        if (comments.TryGetValue(key, out var existing))
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"  Existing: \"{existing.Comment}\"");
            Console.ResetColor();
        }

        Console.Write("  New comment (Enter to cancel): ");
        string? text = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(text)) return;

        comments[key] = new PaperComment(code, fileName, text, DateTime.Now);
        SaveComments(comments);
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"  💬 Saved.");
        Console.ResetColor();
    }

    // ─── Solve ───────────────────────────────────────────────────────────────────

    static void RunSolve(string baseDir = "Papers")
    {
        Console.Write("  Subject code (e.g. 9709): ");
        string code = Console.ReadLine()?.Trim() ?? "";
        if (string.IsNullOrEmpty(code)) return;

        string subjectDir = Path.Combine(baseDir, code);
        if (!Directory.Exists(subjectDir))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  Subject folder not found: {subjectDir}");
            Console.ResetColor();
            return;
        }

        // ── Collect all unsolved PDFs ────────────────────────────────────────────
        var unsolvedFiles = new List<(string FilePath, string FileName, string PaperName, string Year, string Season)>();

        foreach (var paperDir in Directory.GetDirectories(subjectDir).OrderBy(d => d))
        {
            string paperName = Path.GetFileName(paperDir);
            if (paperName.Equals("Solved", StringComparison.OrdinalIgnoreCase)) continue;

            foreach (var yearDir in Directory.GetDirectories(paperDir)
                .Where(d => !Path.GetFileName(d).Equals("Solved", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d))
            {
                string year = Path.GetFileName(yearDir);
                foreach (var seasonDir in Directory.GetDirectories(yearDir).OrderBy(d => d))
                {
                    string season = Path.GetFileName(seasonDir);
                    foreach (var pdf in Directory.GetFiles(seasonDir, "*.pdf").OrderBy(f => f))
                    {
                        unsolvedFiles.Add((pdf, Path.GetFileName(pdf), paperName, year, season));
                    }
                }
            }
        }

        if (unsolvedFiles.Count == 0)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("  No unsolved papers found.");
            Console.ResetColor();
            return;
        }

        // ── Display numbered list ────────────────────────────────────────────────
        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine($"\n  Unsolved papers for {code}:");
        Console.ResetColor();

        string currentPaper = "";
        for (int i = 0; i < unsolvedFiles.Count; i++)
        {
            var (_, fileName, paperName, year, season) = unsolvedFiles[i];
            if (paperName != currentPaper)
            {
                currentPaper = paperName;
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"\n  {paperName}");
                Console.ResetColor();
            }
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Write($"    [{i + 1,2}] ");
            Console.ResetColor();
            Console.WriteLine($"{fileName}  ({year} / {season})");
        }

        // ── Pick paper ───────────────────────────────────────────────────────────
        Console.Write("\n  Enter number to mark as solved: ");
        if (!int.TryParse(Console.ReadLine(), out int choice) || choice < 1 || choice > unsolvedFiles.Count)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("  Invalid selection.");
            Console.ResetColor();
            return;
        }

        var (filePath, selectedFileName, selectedPaper, _, _) = unsolvedFiles[choice - 1];

        // ── Force comment — MUST enter one ──────────────────────────────────────
        string comment = "";
        while (string.IsNullOrWhiteSpace(comment))
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.Write("\n  You MUST leave a comment to mark as solved.\n  💬 Comment: ");
            Console.ResetColor();
            comment = Console.ReadLine()?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(comment))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("  ✘ Comment cannot be empty. Try again.");
                Console.ResetColor();
            }
        }

        // ── Move to Solved folder ────────────────────────────────────────────────
        string solvedDir = Path.Combine(subjectDir, selectedPaper, "Solved");
        Directory.CreateDirectory(solvedDir);
        string destination = Path.Combine(solvedDir, selectedFileName);

        if (File.Exists(destination))
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"  ⚠ Already exists in Solved folder: {selectedFileName}");
            Console.ResetColor();
            return;
        }

        File.Move(filePath, destination);

        // ── Save comment ─────────────────────────────────────────────────────────
        var comments = LoadComments();
        comments[CommentKey(code, selectedFileName)] = new PaperComment(code, selectedFileName, comment, DateTime.Now);
        SaveComments(comments);

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"\n  ✔ Moved to Solved: {selectedFileName}");
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"  💬 Comment saved: \"{comment}\"");
        Console.ResetColor();
    }

    // ─── Track ───────────────────────────────────────────────────────────────────

    static void RunTrack()
    {
        Console.Write("  Subject code: ");
        string code = Console.ReadLine()?.Trim() ?? "";
        if (!string.IsNullOrEmpty(code)) Track(code);
    }

    static void Track(string code, string baseDir = "Papers")
    {
        string subjectDir = Path.Combine(baseDir, code);
        if (!Directory.Exists(subjectDir))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  Subject folder not found: {subjectDir}");
            Console.ResetColor();
            return;
        }

        var comments = LoadComments();
        var allFiles = new List<(string FileName, bool IsSolved, string PaperName, int Year)>();

        foreach (var paperDir in Directory.GetDirectories(subjectDir).OrderBy(d => d))
        {
            string paperName = Path.GetFileName(paperDir);
            if (paperName.Equals("Solved", StringComparison.OrdinalIgnoreCase)) continue;

            string solvedDir = Path.Combine(paperDir, "Solved");
            if (!Directory.Exists(solvedDir)) Directory.CreateDirectory(solvedDir);

            // Add unsolved papers from year/season folders
            foreach (var yearDir in Directory.GetDirectories(paperDir)
                .Where(d => !Path.GetFileName(d).Equals("Solved", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d))
            {
                int.TryParse(Path.GetFileName(yearDir), out int year);
                foreach (var seasonDir in Directory.GetDirectories(yearDir).OrderBy(d => d))
                    foreach (var pdf in Directory.GetFiles(seasonDir, "*.pdf").OrderBy(f => f))
                        allFiles.Add((Path.GetFileName(pdf), false, paperName, year));
            }

            // Add solved papers — extract year from filename e.g. 9231_s24_qp_12.pdf -> 2024
            foreach (var pdf in Directory.GetFiles(solvedDir, "*.pdf", SearchOption.AllDirectories).OrderBy(f => f))
            {
                string fileName = Path.GetFileName(pdf);
                int year = 0;
                var parts = fileName.Split('_');
                if (parts.Length >= 2 && parts[1].Length >= 3)
                    if (int.TryParse(parts[1][1..], out int yy))
                        year = 2000 + yy;

                allFiles.Add((fileName, true, paperName, year));
            }
        }

        int solved = allFiles.Count(f => f.IsSolved);
        int total = allFiles.Count;

        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine($"\n══════════════════════════════════════════");
        Console.WriteLine($"  {code}  —  {solved}/{total} solved  ({(total > 0 ? solved * 100 / total : 0)}%)");
        Console.WriteLine($"══════════════════════════════════════════");
        Console.ResetColor();

        var grouped = allFiles
            .OrderByDescending(f => f.Year)
            .ThenBy(f => f.PaperName)
            .ThenBy(f => f.FileName)
            .GroupBy(f => f.Year);

        foreach (var yearGroup in grouped)
        {
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine($"\n  ── {yearGroup.Key} ──────────────────────────────");
            Console.ResetColor();

            string currentPaper = "";
            foreach (var (fileName, isSolved, paperName, _) in yearGroup)
            {
                if (paperName != currentPaper)
                {
                    currentPaper = paperName;
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine($"\n    {paperName}");
                    Console.ResetColor();
                }

                comments.TryGetValue(CommentKey(code, fileName), out var comment);
                Console.Write("      ");
                Console.ForegroundColor = isSolved ? ConsoleColor.Green : ConsoleColor.Red;
                Console.Write(isSolved ? "✔ " : "✘ ");
                Console.Write(fileName);
                Console.ResetColor();

                if (comment != null)
                {
                    Console.ForegroundColor = ConsoleColor.Cyan;
                    Console.Write($"  💬 {comment.Comment}");
                    Console.ResetColor();
                }

                Console.WriteLine();
            }
        }

        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine($"\n══════════════════════════════════════════");
        Console.ForegroundColor = ConsoleColor.Green;
        Console.Write($"  ✔ {solved} solved  ");
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"✘ {total - solved} pending");
        Console.ResetColor();

        Console.Write("\n  Add/edit a comment? Enter filename (or Enter to skip): ");
        string? input = Console.ReadLine()?.Trim();
        if (!string.IsNullOrEmpty(input)) AddComment(code, input);
    }

    // ─── Redownload ──────────────────────────────────────────────────────────────

    static async Task RunRedownload(string baseDir = "Papers")
    {
        var pdfFiles = Directory.GetFiles(baseDir, "*.pdf", SearchOption.AllDirectories)
            .Where(f => new FileInfo(f).Length == 0 && !f.Split(Path.DirectorySeparatorChar)
                .Any(p => p.Equals("Solved", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Console.WriteLine($"  Found {pdfFiles.Count} PDFs to redownload.");
        int success = 0, failed = 0;

        using HttpClient client = new();
        var failedFiles = new List<string>();

        var tasks = pdfFiles.Select(async filePath =>
        {
            string fileName = Path.GetFileName(filePath);
            string url = $"https://pastpapers.papacambridge.com/directories/CAIE/CAIE-pastpapers/upload/{fileName}";
            try
            {
                Console.WriteLine($"  Downloading {fileName}");
                byte[] data = await client.GetByteArrayAsync(url);
                await File.WriteAllBytesAsync(filePath, data);
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"  ✔ Saved {fileName}");
                Console.ResetColor();
                Interlocked.Increment(ref success);
            }
            catch
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"  ✘ Failed: {fileName}");
                Console.ResetColor();
                failedFiles.Add(filePath);
            }
        });

        await Task.WhenAll(tasks);

        // ── Retry 1 ─────────────────────────────────────────────────────────────
        if (failedFiles.Count > 0)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"\n  Retrying {failedFiles.Count} failed download(s)...");
            Console.ResetColor();

            var retryTasks = failedFiles.ToList().Select(async filePath =>
            {
                string fileName = Path.GetFileName(filePath);
                string url = $"https://pastpapers.papacambridge.com/directories/CAIE/CAIE-pastpapers/upload/{fileName}";
                try
                {
                    byte[] data = await client.GetByteArrayAsync(url);
                    await File.WriteAllBytesAsync(filePath, data);
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine($"  ✔ Retry succeeded: {fileName}");
                    Console.ResetColor();
                    failedFiles.Remove(filePath);
                    Interlocked.Increment(ref success);
                }
                catch
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"  ✘ Retry failed: {fileName}");
                    Console.ResetColor();
                    Interlocked.Increment(ref failed);
                }
            });

            await Task.WhenAll(retryTasks);
        }

        // ── Retry 2 ─────────────────────────────────────────────────────────────
        if (failedFiles.Count > 0)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"\n  Retrying {failedFiles.Count} failed download(s)...");
            Console.ResetColor();

            var retryTasks2 = failedFiles.ToList().Select(async filePath =>
            {
                string fileName = Path.GetFileName(filePath);
                string url = $"https://pastpapers.papacambridge.com/directories/CAIE/CAIE-pastpapers/upload/{fileName}";
                try
                {
                    byte[] data = await client.GetByteArrayAsync(url);
                    await File.WriteAllBytesAsync(filePath, data);
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine($"  ✔ Retry succeeded: {fileName}");
                    Console.ResetColor();
                    failedFiles.Remove(filePath);
                    Interlocked.Increment(ref success);
                }
                catch
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"  ✘ Retry failed: {fileName}");
                    Console.ResetColor();
                    Interlocked.Increment(ref failed);
                }
            });

            await Task.WhenAll(retryTasks2);
        }

        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine($"\n  Done — Success: {success}  Failed: {failed}");
        Console.ResetColor();
    }

    // ─── Clean ───────────────────────────────────────────────────────────────────

    static void RunClean(string baseDir = "Papers")
    {
        int swept = 0;
        foreach (var orphan in Directory.GetFiles(baseDir, "temp.pdf", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(baseDir, "*.tmp", SearchOption.AllDirectories)))
        {
            try
            {
                File.Delete(orphan);
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"  🧹 Deleted: {orphan}");
                Console.ResetColor();
                swept++;
            }
            catch { }
        }
        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine($"\n  Done — Swept: {swept}");
        Console.ResetColor();
        return;

        var pdfFiles = Directory.GetFiles(baseDir, "*.pdf", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar)
                .Any(p => p.Equals("Solved", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Console.WriteLine($"  Found {pdfFiles.Count} PDFs to scan.");
        int modified = 0, clean = 0, errors = 0;

        foreach (var filePath in pdfFiles)
        {
            string tempPath = Path.Combine(Path.GetDirectoryName(filePath)!, "temp.pdf");
            if (File.Exists(tempPath)) File.Delete(tempPath);

            try
            {
                File.Move(filePath, tempPath);

                var pagesToKeep = new List<int>();
                int pageCount;

                using (var reader = new iText.Kernel.Pdf.PdfReader(tempPath))
                using (var srcDoc = new iText.Kernel.Pdf.PdfDocument(reader))
                {
                    pageCount = srcDoc.GetNumberOfPages();
                    for (int i = 1; i <= pageCount; i++)
                    {
                        string text = iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor
                            .GetTextFromPage(
                                srcDoc.GetPage(i),
                                new iText.Kernel.Pdf.Canvas.Parser.Listener
                                    .SimpleTextExtractionStrategy());

                        bool isAdditional = text.Contains("Additional page", StringComparison.OrdinalIgnoreCase);
                        bool isBlank = text.Contains("BLANK PAGE", StringComparison.Ordinal);

                        if (!isAdditional && !isBlank)
                            pagesToKeep.Add(i);
                    }
                }

                if (pagesToKeep.Count == pageCount)
                {
                    File.Move(tempPath, filePath);
                    Console.WriteLine($"  ✔ Clean: {Path.GetFileName(filePath)}");
                    clean++;
                    continue;
                }

                Console.WriteLine($"  ✂ {Path.GetFileName(filePath)}: " +
                                  $"removing {pageCount - pagesToKeep.Count} page(s), " +
                                  $"keeping {pagesToKeep.Count}/{pageCount}");

                using (var reader = new iText.Kernel.Pdf.PdfReader(tempPath))
                using (var writer = new iText.Kernel.Pdf.PdfWriter(filePath, new iText.Kernel.Pdf.WriterProperties()))
                using (var srcDoc = new iText.Kernel.Pdf.PdfDocument(reader))
                using (var destDoc = new iText.Kernel.Pdf.PdfDocument(writer))
                {
                    var merger = new iText.Kernel.Utils.PdfMerger(destDoc);
                    foreach (int p in pagesToKeep)
                        merger.Merge(srcDoc, p, p);
                }

                File.Delete(tempPath);

                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"  ✔ Saved: {Path.GetFileName(filePath)}");
                Console.ResetColor();
                modified++;
            }
            catch (Exception ex)
            {
                if (File.Exists(tempPath) && !File.Exists(filePath))
                    try { File.Move(tempPath, filePath); } catch { }

                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"  ✘ Error on {Path.GetFileName(filePath)}: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
                Console.ResetColor();
                errors++;
            }
        }

        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine($"\n  Done — Modified: {modified}  Clean: {clean}  Errors: {errors}");
        Console.ResetColor();
    }

    // ─── Migrate ─────────────────────────────────────────────────────────────────

    static void MigrateToNewFormat(string baseDir = "Papers")
    {
        foreach (var subjectDir in Directory.GetDirectories(baseDir))
        {
            string code = Path.GetFileName(subjectDir);
            foreach (var yearDir in Directory.GetDirectories(subjectDir))
            {
                if (!int.TryParse(Path.GetFileName(yearDir), out _)) continue;
                string year = Path.GetFileName(yearDir);
                foreach (var paperDir in Directory.GetDirectories(yearDir))
                {
                    string paperName = Path.GetFileName(paperDir);
                    foreach (var seasonDir in Directory.GetDirectories(paperDir))
                    {
                        string season = Path.GetFileName(seasonDir);
                        string newDir = Path.Combine(baseDir, code, paperName, year, season);
                        Directory.CreateDirectory(newDir);
                        foreach (var file in Directory.GetFiles(seasonDir))
                        {
                            string dest = Path.Combine(newDir, Path.GetFileName(file));
                            File.Move(file, dest);
                            Console.WriteLine($"  Moved: {file} -> {dest}");
                        }
                    }
                }
            }
            foreach (var yearDir in Directory.GetDirectories(subjectDir))
            {
                if (!int.TryParse(Path.GetFileName(yearDir), out _)) continue;
                try { Directory.Delete(yearDir, recursive: true); }
                catch { Console.WriteLine($"  Could not delete {yearDir}"); }
            }
        }
        Console.WriteLine("  Migration complete.");
    }

    // ─── Download ────────────────────────────────────────────────────────────────

    static async Task RunDownload()
    {
        int startingYear = 2025;
        int finalYear = 2020;

        Console.Write("  Subject code (e.g. 9709): ");
        if (!int.TryParse(Console.ReadLine(), out int code) || code < 1000 || code > 9999)
        {
            Console.WriteLine("  Invalid code.");
            return;
        }

        Console.Write("  Variants (comma-separated, e.g. 1,2): ");
        var variants = (Console.ReadLine() ?? "")
            .Split(',').Select(v => v.Trim())
            .Where(v => int.TryParse(v, out _)).Select(int.Parse).ToList();

        Console.Write("  Papers (comma-separated, e.g. 1,2,3): ");
        var papers = (Console.ReadLine() ?? "")
            .Split(',').Select(p => p.Trim())
            .Where(p => int.TryParse(p, out _)).Select(int.Parse).ToList();

        Console.Write("  Include Feb/March? (y/n): ");
        bool includeFebMarch = Console.ReadLine()?.Trim().ToLower() == "y";

        var seasons = new List<(string Name, string Prefix)>
        {
            ("Winter", "w"),
            ("Summer", "s")
        };
        if (includeFebMarch) seasons.Insert(0, ("Feb-March", "m"));

        using HttpClient client = new();

        for (int year = startingYear; year >= finalYear; year--)
        {
            foreach (var season in seasons)
            {
                foreach (var paper in papers)
                {
                    string paperFolder = $"Papers\\{code}\\Paper {paper}\\{year}\\{season.Name}";
                    Directory.CreateDirectory(paperFolder);

                    foreach (var variant in variants)
                    {
                        string paperName = $"{code}_{season.Prefix}{year % 100:D2}_qp_{paper}{variant}.pdf";
                        string url = $"https://pastpapers.papacambridge.com/directories/CAIE/CAIE-pastpapers/upload/{paperName}";
                        string filePath = $"{paperFolder}\\{paperName}";

                        try
                        {
                            Console.WriteLine($"  Downloading {paperName}");
                            byte[] data = await client.GetByteArrayAsync(url);
                            await File.WriteAllBytesAsync(filePath, data);
                            Console.ForegroundColor = ConsoleColor.Green;
                            Console.WriteLine($"  ✔ Saved {paperName}");
                            Console.ResetColor();
                        }
                        catch
                        {
                            Console.ForegroundColor = ConsoleColor.Red;
                            Console.WriteLine($"  ✘ Not found: {paperName}");
                            Console.ResetColor();
                        }
                    }
                }
            }
        }
    }
}