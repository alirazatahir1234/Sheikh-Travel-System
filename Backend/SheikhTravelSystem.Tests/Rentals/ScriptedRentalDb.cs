using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Tests.Rentals;

/// <summary>
/// A connection factory for repository tests that need no SQL Server: every statement the repository sends is
/// recorded (text + parameter values) and answered by the test's <paramref name="respond"/> function with the
/// rows SQL Server would return (for an UPDATE: one row per row affected). It proves how the repository reads
/// a result and in which order and transaction it sends its statements; the SQL itself is proven by the
/// live-SQL tests.
/// </summary>
internal sealed class ScriptedRentalDb(Func<string, DataTable?> respond) : IDbConnectionFactory
{
    public List<(string Sql, IReadOnlyDictionary<string, object?> Parameters)> Executed { get; } = [];

    /// <summary>For each executed statement, in order: did it run inside a transaction?</summary>
    public List<bool> InTransaction { get; } = [];
    public int TransactionsBegun { get; private set; }
    public int Commits { get; private set; }

    public IDbConnection CreateConnection() => new Connection(this);

    /// <summary>A one-cell result, as a scalar query returns it.</summary>
    public static DataTable Scalar<T>(T value)
    {
        var table = new DataTable();
        table.Columns.Add("Value", typeof(T));
        table.Rows.Add(value);
        return table;
    }

    /// <summary>The answer to an UPDATE / DELETE that affected <paramref name="rows"/> rows.</summary>
    public static DataTable Affected(int rows)
    {
        var table = new DataTable();
        table.Columns.Add("Row", typeof(int));
        for (var i = 0; i < rows; i++) table.Rows.Add(i);
        return table;
    }

    private DataTable Answer(string sql, IReadOnlyDictionary<string, object?> parameters, bool inTransaction)
    {
        Executed.Add((sql, parameters));
        InTransaction.Add(inTransaction);
        return respond(sql) ?? new DataTable();
    }

    private sealed class Connection(ScriptedRentalDb db) : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } = "";
        public override string Database => "ScriptedDb";
        public override string DataSource => "Scripted";
        public override string ServerVersion => "1.0";
        public override ConnectionState State => ConnectionState.Open;
        public override void ChangeDatabase(string databaseName) { }
        public override void Close() { }
        public override void Open() { }
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
        {
            db.TransactionsBegun++;
            return new Transaction(this, db);
        }

        protected override DbCommand CreateDbCommand() => new Command(this, db);
    }

    private sealed class Transaction(DbConnection connection, ScriptedRentalDb db) : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
        protected override DbConnection DbConnection => connection;
        public override void Commit() => db.Commits++;
        public override void Rollback() { }
    }

    private sealed class Command(DbConnection connection, ScriptedRentalDb db) : DbCommand
    {
        private readonly Parameters _parameters = new();

        [AllowNull]
        public override string CommandText { get; set; } = "";
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => _parameters;
        protected override DbTransaction? DbTransaction { get; set; }
        public override void Cancel() { }
        public override void Prepare() { }
        protected override DbParameter CreateDbParameter() => new Parameter();

        public override int ExecuteNonQuery() => Run().Rows.Count;

        public override object? ExecuteScalar()
        {
            var table = Run();
            return table.Rows.Count == 0 || table.Columns.Count == 0 ? null : table.Rows[0][0];
        }

        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => Run().CreateDataReader();

        private DataTable Run() => db.Answer(
            CommandText,
            _parameters.Items.ToDictionary(p => p.ParameterName, p => p.Value is DBNull ? null : p.Value),
            inTransaction: DbTransaction is not null);
    }

    private sealed class Parameter : DbParameter
    {
        public override DbType DbType { get; set; }
        public override ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }
        [AllowNull]
        public override string ParameterName { get; set; } = "";
        public override int Size { get; set; }
        [AllowNull]
        public override string SourceColumn { get; set; } = "";
        public override bool SourceColumnNullMapping { get; set; }
        public override object? Value { get; set; }
        public override void ResetDbType() { }
    }

    private sealed class Parameters : DbParameterCollection
    {
        public List<DbParameter> Items { get; } = [];
        public override int Count => Items.Count;
        public override object SyncRoot => ((ICollection)Items).SyncRoot;
        public override int Add(object value) { Items.Add((DbParameter)value); return Items.Count - 1; }
        public override void AddRange(Array values) { foreach (var v in values) Items.Add((DbParameter)v!); }
        public override void Clear() => Items.Clear();
        public override bool Contains(object value) => Items.Contains((DbParameter)value);
        public override bool Contains(string value) => Items.Any(p => p.ParameterName == value);
        public override void CopyTo(Array array, int index) => ((ICollection)Items).CopyTo(array, index);
        public override IEnumerator GetEnumerator() => Items.GetEnumerator();
        public override int IndexOf(object value) => Items.IndexOf((DbParameter)value);
        public override int IndexOf(string parameterName) => Items.FindIndex(p => p.ParameterName == parameterName);
        public override void Insert(int index, object value) => Items.Insert(index, (DbParameter)value);
        public override void Remove(object value) => Items.Remove((DbParameter)value);
        public override void RemoveAt(int index) => Items.RemoveAt(index);
        public override void RemoveAt(string parameterName) => Items.RemoveAll(p => p.ParameterName == parameterName);
        protected override DbParameter GetParameter(int index) => Items[index];
        protected override DbParameter GetParameter(string parameterName) => Items.First(p => p.ParameterName == parameterName);
        protected override void SetParameter(int index, DbParameter value) => Items[index] = value;
        protected override void SetParameter(string parameterName, DbParameter value) => Items[IndexOf(parameterName)] = value;
    }
}
