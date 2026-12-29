using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using MySqlConnector;

namespace HitPan.Tests.Integrity;

/// <summary>가짜 연결이 돌려줄 줄들. 칸 이름은 쉼표로 잇는다.</summary>
internal sealed record ScriptedRows(string Columns, params object?[][] Values)
{
    /// <summary>값 하나.</summary>
    public static ScriptedRows One(object? value) => new("v", new[] { value });
}

/// <summary>
/// 받은 문장마다 정해 둔 줄을 돌려주고, 쓴 문장과 넘어온 값을 적어 두는 가짜 연결. DB 없이 제품 함수를 실제로 돌려 보는 시험이 쓴다.
/// </summary>
/// <param name="answer">문장과 값 → 돌려줄 줄들. null 이면 0행.</param>
/// <param name="rowsOf">쓰는 문장이 바꾼 줄 수. 없으면 늘 1.</param>
internal sealed class ScriptedConnection(
    Func<string, IReadOnlyDictionary<string, object?>, ScriptedRows?> answer,
    Func<string, int>? rowsOf = null) : DbConnection
{
    public int Commits { get; private set; }
    public int Rollbacks { get; private set; }
    public List<(string Sql, IReadOnlyDictionary<string, object?> Args)> Writes { get; } = new();

    /// <summary>이 말이 든 쓰기 문장의 값들.</summary>
    public List<IReadOnlyDictionary<string, object?>> WritesTo(string words)
        => Writes.Where(w => w.Sql.Contains(words, StringComparison.Ordinal)).Select(w => w.Args).ToList();

    private DataTable Answer(string sql, IReadOnlyDictionary<string, object?> args)
    {
        var table = new DataTable();
        var rows = answer(sql, args);
        if (rows is null || rows.Values.Length == 0) { table.Columns.Add("none"); return table; }
        var names = rows.Columns.Split(',');
        for (var i = 0; i < names.Length; i++)
            table.Columns.Add(names[i], rows.Values.Select(r => r[i]).FirstOrDefault(v => v is not null)?.GetType() ?? typeof(string));
        foreach (var row in rows.Values) table.Rows.Add(row.Select(v => v ?? DBNull.Value).ToArray());
        return table;
    }

    [AllowNull] public override string ConnectionString { get; set; } = "fake";
    public override string Database => "fake";
    public override string DataSource => "fake";
    public override string ServerVersion => "0";
    public override ConnectionState State => ConnectionState.Open;
    public override void ChangeDatabase(string databaseName) { }
    public override void Close() { }
    public override void Open() { }
    protected override DbTransaction BeginDbTransaction(IsolationLevel il) => new Tx(this);
    protected override DbCommand CreateDbCommand() => new Cmd(this);

    private sealed class Tx(ScriptedConnection db) : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.RepeatableRead;
        protected override DbConnection DbConnection => db;
        public override void Commit() => db.Commits++;
        public override void Rollback() => db.Rollbacks++;
    }

    private sealed class Cmd(ScriptedConnection db) : DbCommand
    {
        private readonly MySqlCommand _parameters = new();
        [AllowNull] public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; } = CommandType.Text;
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; } = db;
        protected override DbParameterCollection DbParameterCollection => _parameters.Parameters;
        protected override DbTransaction? DbTransaction { get; set; }
        public override void Cancel() { }
        public override void Prepare() { }
        protected override DbParameter CreateDbParameter() => new MySqlParameter();

        private Dictionary<string, object?> Args() => _parameters.Parameters.Cast<DbParameter>()
            .ToDictionary(p => p.ParameterName.TrimStart('@'), p => p.Value is DBNull ? null : p.Value, StringComparer.OrdinalIgnoreCase);

        public override int ExecuteNonQuery()
        {
            db.Writes.Add((CommandText, Args()));
            return db.RowsOf(CommandText);
        }

        public override object? ExecuteScalar()
        {
            var t = db.Answer(CommandText, Args());
            return t.Rows.Count == 0 ? null : t.Rows[0][0];
        }

        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => db.Answer(CommandText, Args()).CreateDataReader();
    }

    private int RowsOf(string sql) => rowsOf?.Invoke(sql) ?? 1;
}
