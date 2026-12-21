// 账号（TPL-R173 起，归档 V0.27.6 第一百八十一节）：起昵称就是账号、密码可选、会话落库、账号名和改昵称、锁定、放出不来的昵称、每天起名的次数、游客家当并进账号、老库搬过来。
using System;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void ANicknameIsAnAccountAndAPasswordIsOptional()
        {
            using (var a = new AccountStore(TempFile("a.db")))
            {
                string tok, tok2;
                Assert.Null(a.Start("地主小王", null, "1.1.1.1", T0, out tok));   // 中文昵称可以
                var me = a.Lookup(tok, T0);
                Assert.Equal("地主小王", me.Nickname); Assert.False(me.HasPassword); Assert.Null(me.Login);
                Assert.Equal("account:" + me.Id, me.Identity);
                Assert.Contains("taken", a.Start("地主小王", null, "2.2.2.2", T0, out tok2));
                Assert.Contains("2 to 24", a.Start("王", null, "2.2.2.2", T0, out tok2));
                Assert.Contains("letters, digits", a.Start("bad name!", null, "2.2.2.2", T0, out tok2));
                Assert.Equal("wrong name or password", a.Login("地主小王", "anything at all", T0, out tok2));   // 没设密码：只认这个浏览器
                Assert.Null(a.SetPassword(me.Id, null, "correct horse battery", tok));
                Assert.Null(a.Login("地主小王", "correct horse battery", T0, out tok2));   // 设了密码：别处用昵称加密码登录
                Assert.Equal(me.Id, a.Lookup(tok2, T0).Id);
                Assert.Null(a.Lookup("not-a-token", T0));
                Assert.Contains("old password", a.SetPassword(me.Id, "wrong one here", "another long one", tok));
            }
        }

        [Fact]
        public void SessionsLastThirtyDaysOfDisuseSurviveARestartAndLogOut()
        {
            string path = TempFile("a.db"), tok, other;
            using (var a = new AccountStore(path)) Assert.Null(a.Start("Ganymede_fan", null, "1.1.1.1", T0, out tok));
            using (var a = new AccountStore(path))   // 服务器重启：会话还在
            {
                var me = a.Lookup(tok, T0 + TimeSpan.FromDays(20));   // 用着就顺延
                Assert.NotNull(me);
                Assert.NotNull(a.Lookup(tok, T0 + TimeSpan.FromDays(45)));
                Assert.Null(a.Lookup(tok, T0 + TimeSpan.FromDays(45) + AccountStore.SessionLife + TimeSpan.FromSeconds(1)));   // 30 天没用：过期
            }
            using (var a = new AccountStore(TempFile("b.db")))
            {
                Assert.Null(a.Start("Two_Devices", null, "1.1.1.1", T0, out tok));
                long id = a.Lookup(tok, T0).Id;
                Assert.Null(a.SetPassword(id, null, "correct horse battery", tok));
                Assert.Null(a.Login("Two_Devices", "correct horse battery", T0, out other));
                a.Logout(other, false);
                Assert.Null(a.Lookup(other, T0)); Assert.NotNull(a.Lookup(tok, T0));
                Assert.Null(a.Login("Two_Devices", "correct horse battery", T0, out other));
                Assert.Null(a.SetPassword(id, "correct horse battery", "a brand new password", tok));   // 改密码：别的设备都退出，这一个留着
                Assert.Null(a.Lookup(other, T0)); Assert.NotNull(a.Lookup(tok, T0));
                Assert.Null(a.Login("Two_Devices", "a brand new password", T0, out other));
                a.Logout(tok, true);   // 所有设备退出
                Assert.Null(a.Lookup(tok, T0)); Assert.Null(a.Lookup(other, T0));
            }
        }

        [Fact]
        public void ChangingTheNicknameNeedsAnAccountNameWithAPassword()
        {
            using (var a = new AccountStore(TempFile("a.db")))
            {
                string tok, tok2;
                Assert.Null(a.Start("Old_Name", null, "1.1.1.1", T0, out tok));
                long id = a.Lookup(tok, T0).Id;
                Assert.Contains("account name", a.Rename(id, "New_Name", "1.1.1.1", T0));
                Assert.Contains("password", a.SetLogin(id, "login_of_mine", null, tok, T0));   // 账号名要和密码一起
                Assert.Null(a.SetLogin(id, "login_of_mine", "correct horse battery", tok, T0));
                Assert.Contains("cannot be changed", a.SetLogin(id, "another_login", null, tok, T0));
                Assert.Null(a.Rename(id, "New_Name", "1.1.1.1", T0));
                Assert.Equal("wrong name or password", a.Login("New_Name", "correct horse battery", T0, out tok2));   // 设了账号名：用账号名登录
                Assert.Null(a.Login("login_of_mine", "correct horse battery", T0, out tok2));
                Assert.Null(a.Start("Old_Name", null, "2.2.2.2", T0, out tok2));   // 旧昵称马上放出来
                Assert.Contains("taken", a.Start("login_of_mine", null, "2.2.2.2", T0, out tok2));   // 账号名和昵称共用一个名字空间
                Assert.Contains("taken", a.Start("new_name", null, "2.2.2.2", T0, out tok2));   // 不分大小写
            }
        }

        [Fact]
        public void TenWrongPasswordsLockTheAccountForAWhile()
        {
            using (var a = new AccountStore(TempFile("a.db")))
            {
                string tok, tok2;
                Assert.Null(a.Start("Locked_Out", null, "1.1.1.1", T0, out tok));
                Assert.Null(a.SetPassword(a.Lookup(tok, T0).Id, null, "correct horse battery", tok));
                for (int k = 0; k < AccountStore.FailsToLock; k++) Assert.Equal("wrong name or password", a.Login("Locked_Out", "wrong password!", T0, out tok2));
                Assert.Contains("locked", a.Login("Locked_Out", "correct horse battery", T0 + TimeSpan.FromMinutes(1), out tok2));
                Assert.Null(a.Login("Locked_Out", "correct horse battery", T0 + AccountStore.LockFor + TimeSpan.FromSeconds(1), out tok2));
                // 同一来源一分钟里的尝试次数有上限
                for (int k = 0; k < AccountStore.AttemptsPerMinute; k++) Assert.True(a.Allow("1.2.3.4", T0));
                Assert.False(a.Allow("1.2.3.4", T0)); Assert.True(a.Allow("5.6.7.8", T0)); Assert.True(a.Allow("1.2.3.4", T0 + TimeSpan.FromSeconds(61)));
            }
        }

        [Fact]
        public void IdleNicknamesWithoutAPasswordAreReleasedAndNamesPerDayAreLimited()
        {
            using (var a = new AccountStore(TempFile("a.db")))
            {
                string idle, kept, tok;
                Assert.Null(a.Start("Wanderer", null, "1.1.1.1", T0, out idle));
                Assert.Null(a.Start("Keeper", null, "1.1.1.1", T0, out kept));
                Assert.Null(a.SetPassword(a.Lookup(kept, T0).Id, null, "correct horse battery", kept));
                for (int k = 2; k < AccountStore.NamesPerDay; k++) Assert.Null(a.Start("Many_" + k, null, "1.1.1.1", T0, out tok));   // 同一来源一天 5 个
                Assert.Contains("too many names", a.Start("One_Too_Many", null, "1.1.1.1", T0, out tok));
                Assert.Null(a.Start("One_Too_Many", null, "1.1.1.1", T0 + TimeSpan.FromDays(1) + TimeSpan.FromSeconds(1), out tok));
                var later = T0 + AccountStore.IdleNameRelease + TimeSpan.FromDays(1);
                Assert.Null(a.Start("Wanderer", null, "2.2.2.2", later, out tok));   // 没设密码、30 天没来：放出来
                Assert.Null(a.Lookup(idle, later));
                Assert.Contains("taken", a.Start("Keeper", null, "2.2.2.2", later, out tok));   // 设了密码的不放
            }
        }

        [Fact]
        public void AnOldGuestKeyBecomesTheAccountsStorageKeyOnce()
        {
            using (var a = new AccountStore(TempFile("a.db")))
            {
                string tok, tok2;
                Assert.Null(a.Start("From_Guest", "abcdef0123456789", "1.1.1.1", T0, out tok));
                Assert.Equal("guest:abcdef0123456789", a.Lookup(tok, T0).Identity);   // 原来的装备、仓库都在这个键下：不用搬
                Assert.NotNull(a.InfoOf("guest:abcdef0123456789"));
                Assert.Contains("already belongs", a.Start("Second_Try", "abcdef0123456789", "1.1.1.1", T0, out tok2));
                Assert.Contains("not valid", a.Start("Bad_Key", "no spaces allowed!", "1.1.1.1", T0, out tok2));
            }
        }

        [Fact]
        public void TheOldAccountTableMovesOverAndKeepsNoPlainPassword()
        {
            string path = TempFile("a.db");
            using (var db = new SqliteConnection("Data Source=" + path))
            {
                db.Open();
                var c = db.CreateCommand();
                c.CommandText = "CREATE TABLE accounts (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE COLLATE NOCASE, salt BLOB NOT NULL, hash BLOB NOT NULL, iterations INTEGER NOT NULL, created_utc TEXT NOT NULL);"
                    + "INSERT INTO accounts VALUES (7, 'Landlord_1', $s, $h, 1000, '2026-12-08T00:00:00.0000000Z')";
                byte[] salt = new byte[16];
                c.Parameters.AddWithValue("$s", salt);
                c.Parameters.AddWithValue("$h", System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2("correct horse battery", salt, 1000, System.Security.Cryptography.HashAlgorithmName.SHA256, 32));
                c.ExecuteNonQuery();
            }
            SqliteConnection.ClearAllPools();
            using (var a = new AccountStore(path))
            {
                string tok;
                Assert.Null(a.Login("landlord_1", "correct horse battery", T0, out tok));   // 老账号照旧能登录（名字当昵称）
                var me = a.Lookup(tok, T0);
                Assert.Equal(7, me.Id); Assert.Equal("account:7", me.Identity); Assert.Equal("Landlord_1", me.Nickname); Assert.True(me.HasPassword);
                Assert.Null(a.SetPassword(7, "correct horse battery", "another fine password", tok));
            }
            SqliteConnection.ClearAllPools();
            string file = Encoding.UTF8.GetString(File.ReadAllBytes(path));
            Assert.True(file.IndexOf("correct horse battery", StringComparison.Ordinal) < 0 && file.IndexOf("another fine password", StringComparison.Ordinal) < 0);
        }
    }
}
