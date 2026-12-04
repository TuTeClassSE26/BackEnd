using Npgsql;

namespace TuteClass.IntegrationTests.Infrastructure;

/// <summary>
/// Truy cập trực tiếp Postgres của stack test để kiểm chứng dữ liệu API đã ghi
/// (phần "integration" giữa API ↔ EF Core ↔ DB). Chỉ dùng cho DB test.
/// </summary>
public static class TestDb
{
    public static async Task<T?> ScalarAsync<T>(string sql, params (string Name, object Value)[] args)
    {
        await using var conn = new NpgsqlConnection(TestEnv.DbConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        var result = await cmd.ExecuteScalarAsync();
        return result is null or DBNull ? default : (T)Convert.ChangeType(result, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
    }

    public static async Task<int> ExecuteAsync(string sql, params (string Name, object Value)[] args)
    {
        await using var conn = new NpgsqlConnection(TestEnv.DbConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        return await cmd.ExecuteNonQueryAsync();
    }
}
