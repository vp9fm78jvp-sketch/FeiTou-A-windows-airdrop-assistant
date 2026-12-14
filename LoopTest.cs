// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Message = System.Collections.Generic.Dictionary<string, object>;

// The only transport exercised here is the engine's IPv6 loopback mode.
// Test payloads are random bytes, not playable videos or personal files.
internal static class LoopTest
{
    const int Count = 17;
    const long Total = 329341345L;
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    static string Get(Message m, string key)
    {
        object v;
        return m.TryGetValue(key, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
    }

    static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidDataException(reason);
    }

    // Both children dispatch on background threads. Preserve out-of-order
    // messages (stored can be delivered before sent, or the other way round).
    sealed class Events : IDisposable
    {
        readonly object gate = new object();
        readonly List<Tuple<string, Message>> pending = new List<Tuple<string, Message>>();
        readonly StreamWriter log;
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        string failure;
        bool closed;
        public Events(string file)
        {
            log = new StreamWriter(file, false, Utf8);
            log.AutoFlush = true;
        }
        public void Log(string source, string text)
        {
            lock (gate)
            {
                if (closed) return;
                try { log.WriteLine(DateTime.UtcNow.ToString("o") + " " + source + " " + text); }
                catch (IOException e) { failure = e.Message; Monitor.PulseAll(gate); }
            }
        }
        public void Add(string source, Message item)
        {
            lock (gate)
            {
                if (closed) return;
                string name = Get(item, "event");
                string state = Get(item, "state");
                string line = json.Serialize(item);
                Log(source, line);
                if (name == "fatal" || name == "error" || name == "lost" || name == "exit" ||
                    (name == "send" && (state == "failed" || state == "refused" || state == "cancelled" ||
                        (state == "declined" && Get(item, "id") != "deny"))))
                    failure = source + ": " + line;
                pending.Add(Tuple.Create(source, item));
                Monitor.PulseAll(gate);
            }
        }
        public Message Wait(string source, string name, string id = "", string state = "", int seconds = 45)
        {
            var timer = Stopwatch.StartNew();
            lock (gate)
            {
                for (;;)
                {
                    if (failure != null) throw new InvalidOperationException(failure);
                    for (int n = 0; n < pending.Count; n++)
                    {
                        var ev = pending[n];
                        var m = ev.Item2;
                        if (ev.Item1 != source || Get(m, "event") != name ||
                            (id != "" && Get(m, "id") != id) || (state != "" && Get(m, "state") != state)) continue;
                        pending.RemoveAt(n);
                        return m;
                    }
                    int left = seconds * 1000 - (int)timer.ElapsedMilliseconds;
                    if (left <= 0) throw new TimeoutException("等待超时 " + source + " " + name + " " + id + " " + state);
                    Monitor.Wait(gate, left);
                }
            }
        }
        public void Check()
        {
            lock (gate)
            {
                if (failure != null) throw new InvalidOperationException(failure);
                foreach (var ev in pending)
                {
                    var name = Get(ev.Item2, "event");
                    Require(name != "asked" && name != "stored", "出现额外的接收请求或落盘事件");
                }
            }
        }
        public void Dispose()
        {
            lock (gate) { closed = true; log.Dispose(); }
        }
    }

    static int[] Ports()
    {
        // Keep both random ports reserved until we know they are distinct.
        using (var a = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp))
        using (var b = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp))
        {
            a.Bind(new IPEndPoint(IPAddress.IPv6Loopback, 0));
            b.Bind(new IPEndPoint(IPAddress.IPv6Loopback, 0));
            return new[] { ((IPEndPoint)a.LocalEndPoint).Port, ((IPEndPoint)b.LocalEndPoint).Port };
        }
    }

    static Air Start(Events events, string label, string inbox, string keys, int port, int target)
    {
        return new Air("Near-" + label, inbox, keys,
            m => events.Add(label, m), s => events.Log(label + " stderr", s),
            () => events.Add(label, new Message { { "event", "exit" } }), port, target);
    }

    static void Ready(Events events, string label, int port)
    {
        Require(Get(events.Wait(label, "ready"), "protocol") == "1", "引擎协议版本不匹配");
        Require(Convert.ToBoolean(events.Wait(label, "link")["up"]), "回环连接未建立");
        var bound = events.Wait(label, "receiving");
        Require(Convert.ToBoolean(bound["on"]) && Convert.ToInt32(bound["port"]) == port, "回环端口不可用");
    }

    static string Peer(Events events, Air engine, string self, string other)
    {
        engine.Send(new { @do = "look", on = true });
        var m = events.Wait(self, "peer");
        Require(Get(m, "name") == "Near-" + other && Get(m, "address") == "::1" && Get(m, "id") != "",
            "找到的接收端不属于本次回环测试");
        return Get(m, "id");
    }

    static string Hash(string file)
    {
        using (var alg = SHA256.Create())
        using (var input = File.OpenRead(file))
            return BitConverter.ToString(alg.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
    }

    static string[] Fixtures(string folder)
    {
        var files = new string[Count];
        var buffer = new byte[1 << 20];
        using (var rng = RandomNumberGenerator.Create())
        {
            for (int i = 0; i < Count; i++)
            {
                files[i] = Path.Combine(folder, "模拟视频 " + (i + 1).ToString("00") + ".mov");
                long remaining = Total / Count + (i < Total % Count ? 1 : 0);
                using (var outFile = new FileStream(files[i], FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    while (remaining > 0)
                    {
                        rng.GetBytes(buffer);
                        int n = (int)Math.Min(buffer.Length, remaining);
                        outFile.Write(buffer, 0, n);
                        remaining -= n;
                    }
                }
            }
        }
        Require(files.Sum(f => new FileInfo(f).Length) == Total, "模拟文件总大小错误");
        return files;
    }

    static Message Transfer(Events events, Air sender, Air receiver, string source, string dest,
        string peer, string id, string[] files, string inbox, bool accept)
    {
        var before = new HashSet<string>(Directory.GetFiles(inbox), StringComparer.OrdinalIgnoreCase);
        var expected = files.ToDictionary(f => Path.GetFileName(f), f => Hash(f), StringComparer.Ordinal);
        var elapsed = Stopwatch.StartNew();
        sender.Send(new { @do = "send", id = id, peer = peer, files = files });
        var ask = events.Wait(dest, "asked");
        string incoming = Get(ask, "id");
        Require(incoming != "" && Convert.ToBoolean(ask["waits"]), "未等待手动接收确认");
        Require(Get(ask, "sender") == "Near-" + source, "发件人名称与测试不符");
        var announced = (object[])ask["files"];
        Require(announced.Length == files.Length &&
            new HashSet<string>(announced.Select(x => Get((Message)x, "name"))).SetEquals(expected.Keys), "请求清单错误");
        long bytes = files.Sum(f => new FileInfo(f).Length);
        Require(Convert.ToInt64(ask["total"]) == bytes, "接收请求报告的总字节数不符");
        Require(before.SetEquals(Directory.GetFiles(inbox)), "答复前已写入接收文件夹");
        receiver.Send(new { @do = "answer", id = incoming, accept = accept });
        var answered = events.Wait(dest, "answered", incoming);
        Require(Get(answered, "how") == (accept ? "accepted" : "declined"), "答复状态不符");
        var result = new Message {
            { "from", source }, { "to", dest }, { "sendId", id }, { "receiveId", incoming },
            { "count", files.Length }, { "bytes", bytes }, { "manualAnswer", Get(answered, "how") }
        };
        if (!accept)
        {
            events.Wait(source, "send", id, "declined");
            Require(before.SetEquals(Directory.GetFiles(inbox)), "拒绝后仍收到了文件");
            result["noNewFile"] = true;
            return result;
        }
        events.Wait(source, "send", id, "sent", 240);
        var stored = events.Wait(dest, "stored", incoming, "", 60);
        elapsed.Stop();
        Require(Path.GetFullPath(Get(stored, "folder")).Equals(Path.GetFullPath(inbox), StringComparison.OrdinalIgnoreCase),
            "接收路径不符");
        string[] names = ((object[])stored["names"]).Cast<string>().ToArray();
        Require(names.Length == expected.Count && new HashSet<string>(names).SetEquals(expected.Keys), "实收文件名不符");
        Require(Directory.GetFiles(inbox).Length == before.Count + names.Length, "接收目录文件数不符");
        var verified = new List<Message>();
        foreach (string name in names)
        {
            string path = Path.Combine(inbox, name);
            string hash = Hash(path);
            Require(hash == expected[name], "SHA-256 不符 " + name);
            verified.Add(new Message {
                { "name", name }, { "bytes", new FileInfo(path).Length },
                { "sourceSHA256", expected[name] }, { "receivedSHA256", hash }
            });
        }
        result["verifiedFiles"] = verified;
        result["loopbackMilliseconds"] = elapsed.ElapsedMilliseconds;
        return result;
    }

    public static void Run(string workDir)
    {
        if (String.IsNullOrWhiteSpace(workDir)) throw new ArgumentException("测试工作目录不能为空");
        string root = Directory.CreateDirectory(Path.GetFullPath(workDir)).FullName;
        string scratch = Directory.CreateDirectory(Path.Combine(root, "air-test-" + Guid.NewGuid().ToString("N"))).FullName;
        string summary = Path.Combine(root, "loopback-result.json");
        var json = new JavaScriptSerializer();
        var report = new Message {
            { "passed", false }, { "startedUtc", DateTime.UtcNow.ToString("o") },
            { "transport", "IPv6 ::1, two local Air processes" }, { "syntheticVideoPayloads", true },
            { "realPhoneTested", false }
        };
        File.WriteAllText(summary, json.Serialize(report), Utf8);
        try
        {
            string outbox = Directory.CreateDirectory(Path.Combine(scratch, "out")).FullName;
            string ai = Directory.CreateDirectory(Path.Combine(scratch, "A")).FullName;
            string bi = Directory.CreateDirectory(Path.Combine(scratch, "B")).FullName;
            var files = Desktop.DroppedBatchForLoopback(Fixtures(outbox));
            report["routedFromWpfDrop"]=true;
            const string message = "近传回环核验\r\n第二行，中文与空格 abc 123 🌊";
            string note = Path.Combine(outbox, "反向文字.txt");
            string denied = Path.Combine(outbox, "拒绝接收.txt");
            File.WriteAllText(note, message, Utf8);
            File.WriteAllText(denied, "此文件不应出现在接收目录。", Utf8);
            int[] ports = Ports();
            using (var events = new Events(Path.Combine(root, "loopback-events.log")))
            using (var a = Start(events, "A", ai, Path.Combine(scratch, "keysA"), ports[0], ports[1]))
            using (var b = Start(events, "B", bi, Path.Combine(scratch, "keysB"), ports[1], ports[0]))
            {
                Ready(events, "A", ports[0]);
                Ready(events, "B", ports[1]);
                string targetB = Peer(events, a, "A", "B");
                string targetA = Peer(events, b, "B", "A");
                report["batch"] = Transfer(events, a, b, "A", "B", targetB, "batch", files, bi, true);
                report["reverse"] = Transfer(events, b, a, "B", "A", targetA, "back", new[] { note }, ai, true);
                Require(File.ReadAllText(Path.Combine(ai, Path.GetFileName(note)), Utf8) == message, "反向文字解码不符");
                report["decline"] = Transfer(events, a, b, "A", "B", targetB, "deny", new[] { denied }, bi, false);
                events.Check();
            }
            report["passed"] = true;
        }
        catch (Exception e)
        {
            report["error"] = e.ToString();
            throw;
        }
        finally
        {
            report["completedUtc"] = DateTime.UtcNow.ToString("o");
            // Only remove the uniquely generated test subtree. Preserve logs
            // and the hash report in the parent directory for verification.
            try
            {
                if (Path.GetDirectoryName(scratch).TrimEnd(Path.DirectorySeparatorChar) == root.TrimEnd(Path.DirectorySeparatorChar)
                    && Path.GetFileName(scratch).StartsWith("air-test-", StringComparison.Ordinal)
                    && (File.GetAttributes(scratch) & FileAttributes.ReparsePoint) == 0)
                    Directory.Delete(scratch, true);
            }
            catch (Exception ex) { report["cleanupWarning"] = ex.Message; }
            File.WriteAllText(summary, json.Serialize(report), Utf8);
        }
    }
}
