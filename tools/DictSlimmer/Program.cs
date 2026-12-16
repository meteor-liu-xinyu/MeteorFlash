using Microsoft.Data.Sqlite;

// 把官方 ECDICT 全量 SQLite 重建为 MeteorFlash 用的精简词典：
// 只保留查询用到的 9 列，去掉 4 个冗余索引（原库 4 个索引占了大半体积）。
// 词条（约 340 万条）一条不删，查询语义与原库一致（word 精确匹配、NOCASE）。
if (args.Length != 2)
{
    Console.Error.WriteLine("用法: DictSlimmer <源 stardict.db> <输出 stardict.db>");
    return 2;
}
var src = Path.GetFullPath(args[0]);
var dst = Path.GetFullPath(args[1]);
if (!File.Exists(src))
{
    Console.Error.WriteLine($"源词典不存在: {src}");
    return 1;
}
Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
foreach (var p in new[] { dst, dst + "-journal", dst + "-wal", dst + "-shm" })
    if (File.Exists(p)) File.Delete(p);

var sw = System.Diagnostics.Stopwatch.StartNew();
var cs = new SqliteConnectionStringBuilder
{
    DataSource = dst,
    Mode = SqliteOpenMode.ReadWriteCreate,
    Pooling = false,
}.ToString();
using (var con = new SqliteConnection(cs))
{
    con.Open();
    void Exec(string sql)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = 300;
        cmd.ExecuteNonQuery();
    }
    Exec("PRAGMA journal_mode=OFF; PRAGMA synchronous=OFF; PRAGMA temp_store=MEMORY; PRAGMA cache_size=-200000;");
    Exec($"ATTACH DATABASE '{src.Replace("'", "''")}' AS src;");
    Exec("""
        CREATE TABLE stardict (
            word VARCHAR(64) COLLATE NOCASE NOT NULL PRIMARY KEY,
            phonetic VARCHAR(64),
            definition TEXT,
            translation TEXT,
            pos VARCHAR(16),
            tag VARCHAR(16),
            collins INTEGER DEFAULT(0),
            oxford INTEGER DEFAULT(0),
            exchange TEXT
        );
        INSERT INTO stardict (word, phonetic, definition, translation, pos, tag, collins, oxford, exchange)
        SELECT word, phonetic, definition, translation, pos, tag,
               coalesce(collins, 0), coalesce(oxford, 0), exchange
        FROM src.stardict
        ORDER BY word COLLATE NOCASE;
        """);
    long srcCount, dstCount;
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "SELECT (SELECT count(*) FROM src.stardict), (SELECT count(*) FROM stardict)";
        using var r = cmd.ExecuteReader();
        r.Read();
        srcCount = r.GetInt64(0);
        dstCount = r.GetInt64(1);
    }
    if (srcCount != dstCount)
    {
        Console.Error.WriteLine($"词条数不一致：源 {srcCount}，精简后 {dstCount}，已中止。");
        return 1;
    }
    Exec("DETACH DATABASE src; ANALYZE; VACUUM;");
}
var info = new FileInfo(dst);
Console.WriteLine($"精简词典已生成: {dst}（{info.Length / 1024.0 / 1024.0:F1} MB，耗时 {sw.Elapsed.TotalSeconds:F1}s）");
return 0;
