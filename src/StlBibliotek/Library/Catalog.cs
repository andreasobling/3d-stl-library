using System.IO;
using System.Runtime.InteropServices;

namespace StlBibliotek;

internal sealed class Catalog : IDisposable
{
    private const string Library = "winsqlite3.dll";
    private const int Row = 100;
    private const int Done = 101;
    private IntPtr db;

    public Catalog(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        try
        {
            Check(sqlite3_open(file, out db));
            Check(sqlite3_busy_timeout(db, 5000));
            Execute("CREATE TABLE IF NOT EXISTS settings (id INTEGER PRIMARY KEY CHECK(id=1), root TEXT NOT NULL)");
            Execute("""
                CREATE TABLE IF NOT EXISTS models (
                    path_key TEXT PRIMARY KEY, path TEXT NOT NULL, size INTEGER NOT NULL, modified INTEGER NOT NULL,
                    missing INTEGER NOT NULL DEFAULT 0, printed INTEGER NOT NULL DEFAULT 0, note TEXT NOT NULL DEFAULT ''
                )
                """);

        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string Root
    {
        get
        {
            using var query = new Statement(this, "SELECT root FROM settings WHERE id=1");
            return query.Read() ? query.Text(0) : @"D:\3D printing";
        }
        set => Execute("INSERT INTO settings(id,root) VALUES(1,?1) ON CONFLICT(id) DO UPDATE SET root=excluded.root", value);
    }

    public List<ModelEntry> Load(string root)
    {
        using var query = new Statement(this, "SELECT path,note,printed,missing FROM models WHERE path_key LIKE ?1 ESCAPE '!'");
        query.Bind(1, Pattern(root));
        var result = new List<ModelEntry>();
        while (query.Read())
            result.Add(new(query.Text(0), query.Text(1), query.Number(2) != 0, query.Number(3) != 0));
        return result;
    }

    public void Save(string path, string note, bool printed) =>
        Execute("UPDATE models SET note=?2,printed=?3 WHERE path_key=?1", Key(path), note, printed ? 1L : 0L);

    public void Update(string root, ScanResult scan)
    {
        string pattern = Pattern(root);
        Execute("BEGIN IMMEDIATE");
        try
        {
            if (scan.Errors == 0)
                Execute("UPDATE models SET missing=1 WHERE path_key LIKE ?1 ESCAPE '!' AND missing=0", pattern);

            // A file keeps its metadata when the selected library root changes.
            using var upsert = new Statement(this, """
                INSERT INTO models(path_key,path,size,modified) VALUES(?1,?2,?3,?4)
                ON CONFLICT(path_key) DO UPDATE SET path=excluded.path,size=excluded.size,
                    modified=excluded.modified,missing=0
                """);
            foreach (var item in scan.Files)
            {
                upsert.Bind(1, Key(item.Path));
                upsert.Bind(2, item.Path);
                upsert.Bind(3, item.Size);
                upsert.Bind(4, item.Modified);
                upsert.Run();
                upsert.Reset();
            }
            Execute("COMMIT");
        }
        catch
        {
            Execute("ROLLBACK");
            throw;
        }
    }

    public int RemoveMissing(IReadOnlyList<string> paths)
    {
        int removed = 0;
        Execute("BEGIN IMMEDIATE");
        try
        {
            using var delete = new Statement(this, "DELETE FROM models WHERE path_key=?1 AND missing=1");
            foreach (string path in paths)
            {
                if (File.Exists(path)) continue;
                delete.Bind(1, Key(path));
                delete.Run();
                removed += sqlite3_changes(db);
                delete.Reset();
            }
            Execute("COMMIT");
            return removed;
        }
        catch
        {
            Execute("ROLLBACK");
            throw;
        }
    }

    private static string Key(string path) => Path.TrimEndingDirectorySeparator(path).ToUpperInvariant();

    private static string Pattern(string root)
    {
        string prefix = Key(root);
        if (!Path.EndsInDirectorySeparator(prefix)) prefix += Path.DirectorySeparatorChar;
        return prefix.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
    }

    private void Execute(string sql, params object[] values)
    {
        using var statement = new Statement(this, sql);
        for (int i = 0; i < values.Length; i++) statement.Bind(i + 1, values[i]);
        statement.Run();
    }

    private void Check(int result)
    {
        if (result != 0)
            throw new IOException(db == IntPtr.Zero ? $"SQLite-fejl {result}" :
                Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));
    }

    public void Dispose()
    {
        if (db == IntPtr.Zero) return;
        sqlite3_close(db);
        db = IntPtr.Zero;
    }

    private sealed class Statement : IDisposable
    {
        private readonly Catalog owner;
        private readonly IntPtr handle;

        public Statement(Catalog owner, string sql)
        {
            this.owner = owner;
            owner.Check(sqlite3_prepare_v2(owner.db, sql, -1, out handle, IntPtr.Zero));
        }

        public void Bind(int index, object value) => owner.Check(value is string text
            ? sqlite3_bind_text(handle, index, text, System.Text.Encoding.UTF8.GetByteCount(text), new IntPtr(-1))
            : sqlite3_bind_int64(handle, index, (long)value));

        public bool Read()
        {
            int result = sqlite3_step(handle);
            if (result == Row) return true;
            if (result == Done) return false;
            owner.Check(result);
            return false;
        }

        public int Number(int index) => sqlite3_column_int(handle, index);
        public string Text(int index) => Marshal.PtrToStringUTF8(sqlite3_column_text(handle, index),
            sqlite3_column_bytes(handle, index)) ?? "";
        public void Run() => Read();
        public void Reset() => owner.Check(sqlite3_reset(handle));
        public void Dispose() => sqlite3_finalize(handle);
    }

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_open([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out IntPtr db);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_changes(IntPtr db);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_close(IntPtr db);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_busy_timeout(IntPtr db, int milliseconds);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sqlite3_errmsg(IntPtr db);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int bytes, out IntPtr statement, IntPtr tail);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_bind_text(IntPtr statement, int index, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, int bytes, IntPtr destructor);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_bind_int64(IntPtr statement, int index, long value);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_step(IntPtr statement);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_reset(IntPtr statement);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_finalize(IntPtr statement);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_column_int(IntPtr statement, int index);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sqlite3_column_text(IntPtr statement, int index);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_column_bytes(IntPtr statement, int index);
}