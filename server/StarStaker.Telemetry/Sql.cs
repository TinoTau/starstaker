// 发一条 SQL（账号、聊天、对局记录共用；参数按次序写成 $0、$1……）。不加锁：各个库自己锁。
using System;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace StarStaker.Telemetry
{
    static class Sql
    {
        public static SqliteCommand Cmd(this SqliteConnection db, string sql, params object[] args)
        {
            var c = db.CreateCommand(); c.CommandText = sql;
            for (int k = 0; k < args.Length; k++) c.Parameters.AddWithValue("$" + k.ToString(CultureInfo.InvariantCulture), args[k] ?? DBNull.Value);
            return c;
        }
        /// <summary>改了几行。</summary>
        public static int Run(this SqliteConnection db, string sql, params object[] args) { using (var c = db.Cmd(sql, args)) return c.ExecuteNonQuery(); }
    }
}
