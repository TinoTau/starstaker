#!/usr/bin/env python3
# 把三座测试用的堡垒（TPL-R29“帮我生成几个蓝图建筑用于测试”）加进堡垒库 data/forts.db，记在指定的人名下。
# 用法：python3 tools/test-forts/add.py data/forts.db <owner>     （owner 不给：用库里存着 my-fortress 的那个人）
# 只加不改：编号已经在库里的跳过；同名的不动（不会碰用户自己存的 my-fortress）。服务器开着也可以跑。
import sqlite3, sys, os, datetime
FORTS = {"test-walls": "688f1c18a6544c7d", "test-facilities": "3c5035fb4f5dab48", "test-default-fort": "16334fae52b61fb8"}
db = sys.argv[1]; here = os.path.dirname(os.path.abspath(__file__))
c = sqlite3.connect(db); c.execute("pragma journal_mode=memory")
owner = sys.argv[2] if len(sys.argv) > 2 else None
if owner is None:
    rows = c.execute("select distinct owner from vehicles where name = 'my-fortress'").fetchall()
    if len(rows) != 1: sys.exit("cannot tell whose fortresses these are: %d owners have a 'my-fortress'; pass the owner" % len(rows))
    owner = rows[0][0]
for name, fid in FORTS.items():
    if c.execute("select count(*) from vehicles where id = ?", (fid,)).fetchone()[0]: print(name, "already there"); continue
    if c.execute("select count(*) from vehicles where owner = ? and name = ?", (owner, name)).fetchone()[0]: print(name, "name taken, skipped"); continue
    text = open(os.path.join(here, name + ".txt"), encoding="utf-8").read()
    c.execute("insert into vehicles (id, name, owner, blueprint, uploaded) values (?, ?, ?, ?, ?)", (fid, name, owner, text, datetime.datetime.utcnow().strftime("%Y-%m-%dT%H:%M:%S.0000000Z")))
    print(name, "added for", owner)
c.commit(); c.close()
