using System.IO.Compression;
using System.Net.Http.Headers;
using Microsoft.Data.Sqlite;

namespace MeteorFlash.Core.Dictionary;

/// <summary>ECDICT 离线英汉词典（SQLite 只读，MIT）。</summary>
public sealed class Ecdict
{
    public const string DownloadUrl =
        "https://github.com/skywind3000/ECDICT/releases/download/1.0.28/ecdict-sqlite-28.zip";

    private readonly object _gate = new();
    private SqliteConnection? _conn;

    /// <summary>默认词典目录：程序目录下的 dict/（随程序便携存放，不写系统盘用户目录）。</summary>
    public static string DefaultDirectory => Path.Combine(AppContext.BaseDirectory, "dict");

    /// <summary>旧版默认目录（%LOCALAPPDATA%\pot-meteor\dict），仅用于一次性迁移。</summary>
    private static string LegacyDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "pot-meteor", "dict");

    public string Directory { get; }
    public string DbPath { get; }

    public Ecdict(string? directory = null)
    {
        Directory = directory ?? DefaultDirectory;
        DbPath = Path.Combine(Directory, "stardict.db");
        if (directory == null) MigrateLegacy();
    }

    /// <summary>程序目录尚无词典但旧位置有：搬到程序目录，免得重新下载 206MB。</summary>
    private void MigrateLegacy()
    {
        try
        {
            if (IsInstalled) return;
            var legacy = Path.Combine(LegacyDirectory, "stardict.db");
            if (!File.Exists(legacy)) return;
            System.IO.Directory.CreateDirectory(Directory);
            File.Move(legacy, DbPath);
            Log.Info($"旧 ECDICT 已迁移: {legacy} -> {DbPath}");
            try
            {
                if (System.IO.Directory.GetFileSystemEntries(LegacyDirectory).Length == 0)
                    System.IO.Directory.Delete(LegacyDirectory);
            }
            catch { }
        }
        catch (Exception ex)
        {
            Log.Warn("迁移旧 ECDICT 失败（将使用新目录重新下载）: " + ex.Message);
        }
    }

    public bool IsInstalled => File.Exists(DbPath) && new FileInfo(DbPath).Length > 1024 * 1024;

    private SqliteConnection? Connection()
    {
        if (!IsInstalled) return null;
        lock (_gate)
        {
            try
            {
                if (_conn != null) return _conn;
                var cs = new SqliteConnectionStringBuilder
                {
                    DataSource = DbPath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Cache = SqliteCacheMode.Shared,
                }.ToString();
                _conn = new SqliteConnection(cs);
                _conn.Open();
                using var cmd = _conn.CreateCommand();
                cmd.CommandText = "PRAGMA cache_size=-4000; PRAGMA query_only=1;";
                cmd.ExecuteNonQuery();
                return _conn;
            }
            catch (Exception ex)
            {
                Log.Error("打开 ECDICT 失败", ex);
                _conn?.Dispose();
                _conn = null;
                return null;
            }
        }
    }

    public DictionaryEntry? Lookup(string word)
    {
        if (string.IsNullOrWhiteSpace(word)) return null;
        word = word.Trim();
        lock (_gate)
        {
            var conn = Connection();
            if (conn == null) return null;
            try
            {
                const string sql = "SELECT word, phonetic, translation, definition, pos, tag, collins, oxford, exchange " +
                                   "FROM stardict WHERE word = @w COLLATE NOCASE LIMIT 1";
                var e = Query(conn, sql, ("@w", word));
                if (e != null) return e;

                // 变形回查：真实 ECDICT 里屈折形式本身就是词条（went/running 等），直接查询即可命中；
                // 只有极少数缺失时才按词尾规则剥词缀再查（每次都是走 UNIQUE 索引的毫秒级查询，
                // 不能用 exchange LIKE '%x%' 全表扫描 —— 340 万行实测要 1.1s）。
                foreach (var cand in Candidates(word))
                {
                    e = Query(conn, sql, ("@w", cand));
                    if (e != null) return e;
                }
                return null;
            }
            catch (Exception ex)
            {
                Log.Error("ECDICT 查询失败", ex);
                try { _conn?.Dispose(); } catch { }
                _conn = null;
                return null;
            }
        }
    }

    /// <summary>按常见英语词尾规则给出可能的原形（按可信度排序，去重）。</summary>
    private static List<string> Candidates(string word)
    {
        var w = word.ToLowerInvariant();
        var list = new List<string>();
        if (w.Length < 3 || w.Contains(' ')) return list;
        var seen = new HashSet<string> { w };

        void Add(string c)
        {
            if (c.Length >= 2 && seen.Add(c)) list.Add(c);
        }

        void Strip(string suffix, bool addE, bool undouble)
        {
            if (!w.EndsWith(suffix, StringComparison.Ordinal) || w.Length <= suffix.Length) return;
            var b = w[..^suffix.Length];
            if (addE) Add(b + "e");
            Add(b);
            if (undouble && b.Length >= 2 && b[^1] == b[^2] && "bdgklmnprst".Contains(b[^1]))
                Add(b[..^1]);
        }

        // 不规则：ies → y, ier/iest → y
        if (w.EndsWith("ies", StringComparison.Ordinal)) Add(w[..^3] + "y");
        if (w.EndsWith("ier", StringComparison.Ordinal)) Add(w[..^3] + "y");
        if (w.EndsWith("iest", StringComparison.Ordinal)) Add(w[..^4] + "y");
        Strip("ing", addE: true, undouble: true);
        Strip("ed", addE: true, undouble: true);
        Strip("est", addE: false, undouble: true);
        Strip("er", addE: false, undouble: true);
        Strip("es", addE: false, undouble: false);
        Strip("s", addE: false, undouble: false);
        Strip("ly", addE: false, undouble: false);
        return list;
    }

    private static DictionaryEntry? Query(SqliteConnection conn, string sql, params (string Name, string Value)[] args)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;

        string S(int i) => r.IsDBNull(i) ? "" : r.GetValue(i)?.ToString() ?? "";
        int I(int i) => r.IsDBNull(i) ? 0 : int.TryParse(r.GetValue(i)?.ToString(), out var v) ? v : 0;

        var entry = new DictionaryEntry
        {
            Word = S(0),
            Phonetic = S(1),
            Definition = S(3),
            Pos = S(4),
            Tags = S(5),
            Collins = I(6),
            Oxford = I(7),
            Exchange = S(8),
        };
        var raw = S(2).Replace("\\n", "\n");
        entry.Translations = raw.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .ToList();
        entry.Definition = entry.Definition.Replace("\\n", "\n");
        return entry;
    }

    /// <summary>下载并解压 ECDICT 到本地词典目录（约 206MB，首次使用时按需下载）。</summary>
    public async Task DownloadAsync(IProgress<double>? progress, CancellationToken ct)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var zipPath = Path.Combine(Directory, "ecdict.zip");
        var tmpDb = DbPath + ".tmp";

        using var handler = new HttpClientHandler { AllowAutoRedirect = true };
        using var http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MeteorFlash/1.0");

        try
        {
            Exception? lastErr = null;
            var urls = new[]
            {
                DownloadUrl,
                "https://gh-proxy.com/" + DownloadUrl,
                "https://ghfast.top/" + DownloadUrl,
            };
            progress?.Report(0);
            foreach (var url in urls)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    Log.Info("开始下载 ECDICT: " + url);
                    using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                    resp.EnsureSuccessStatusCode();
                    var total = resp.Content.Headers.ContentLength ?? -1;
                    await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    await using var dst = File.Create(zipPath);
                    var buf = new byte[81920];
                    long read = 0;
                    int n;
                    while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                    {
                        await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                        read += n;
                        if (total > 0) progress?.Report(0.8 * read / total);
                    }
                    lastErr = null;
                    break;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    lastErr = ex;
                    Log.Warn($"ECDICT 下载源失败（{url}）: {ex.Message}");
                    try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
                }
            }
            if (lastErr != null) throw lastErr;

            progress?.Report(0.85);
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals("stardict.db", StringComparison.OrdinalIgnoreCase))
                            ?? zip.Entries.FirstOrDefault(e => e.Name.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidDataException("压缩包中没有找到 stardict.db");
                entry.ExtractToFile(tmpDb, overwrite: true);
            }
            progress?.Report(0.95);

            // 校验：能打开并读到 stardict 表
            var cs = new SqliteConnectionStringBuilder { DataSource = tmpDb, Mode = SqliteOpenMode.ReadOnly }.ToString();
            using (var check = new SqliteConnection(cs))
            {
                check.Open();
                using var cmd = check.CreateCommand();
                cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='stardict'";
                if (Convert.ToInt64(cmd.ExecuteScalar()) == 0)
                    throw new InvalidDataException("stardict.db 缺少 stardict 表");
            }

            lock (_gate)
            {
                _conn?.Dispose();
                _conn = null;
            }
            File.Move(tmpDb, DbPath, overwrite: true);
            progress?.Report(1);
            Log.Info($"ECDICT 已安装: {DbPath}");
        }
        finally
        {
            try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
            try { if (File.Exists(tmpDb)) File.Delete(tmpDb); } catch { }
        }
    }
}
