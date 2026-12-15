using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Lumina.Excel.Sheets;
using Microsoft.Data.Sqlite;

namespace SubmarineLogSheet;

/// <summary>SubmarineTracker のDBを読み、新しい取得ログと艦の状態を Apps Script へ送る。</summary>
internal sealed class Exporter : IDisposable
{
    private const int BatchSize = 500;

    // パーツID 1〜40 を4つずつ区切った順番（船体・船尾・船首・艦橋）
    private static readonly string[] PartClass = ["S", "U", "W", "C", "Y", "S改", "U改", "W改", "C改", "Y改"];
    private static readonly int[] PartRank = [1, 15, 25, 35, 45, 50, 50, 50, 50, 50];

    private readonly Plugin plugin;
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(90) };
    private int running;
    private DateTime lastSubsSent = DateTime.MinValue;

    public string Status { get; private set; } = "未実行";
    public DateTime? LastSuccess { get; private set; }
    public string? LastError { get; private set; }

    public Exporter(Plugin plugin) => this.plugin = plugin;

    public string DbPath =>
        !string.IsNullOrWhiteSpace(plugin.Config.DbPathOverride)
            ? plugin.Config.DbPathOverride
            : Path.Combine(Plugin.PluginInterface.ConfigDirectory.Parent!.FullName, "SubmarineTracker", "submarine-sqlite.db");

    public void RunInBackground(bool manual)
    {
        if (Interlocked.Exchange(ref running, 1) == 1)
            return;

        Task.Run(async () =>
        {
            try
            {
                var sent = await RunAsync(manual);
                LastError = null;
                if (manual)
                    Print($"[SubLog] 送信しました（取得ログ {sent} 件）");
            }
            catch (Exception e)
            {
                LastError = e.Message;
                Status = "エラー";
                Plugin.Log.Error(e, "Submarine log export failed");
                if (manual)
                    Print($"[SubLog] 送信に失敗しました：{e.Message}", true);
            }
            finally
            {
                Interlocked.Exchange(ref running, 0);
            }
        });
    }

    private static void Print(string msg, bool error = false) =>
        Plugin.Framework.RunOnFrameworkThread(() =>
        {
            if (error) Plugin.Chat.PrintError(msg);
            else Plugin.Chat.Print(msg);
        });

    private async Task<int> RunAsync(bool manual)
    {
        var cfg = plugin.Config;
        if (string.IsNullOrWhiteSpace(cfg.WebAppUrl))
            throw new InvalidOperationException("WebアプリのURLが未設定です");
        if (!File.Exists(DbPath))
            throw new FileNotFoundException($"SubmarineTrackerのDBが見つかりません：{DbPath}");

        Status = "確認中";
        var connString = new SqliteConnectionStringBuilder
        {
            DataSource = DbPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();

        var total = 0;
        var sendSubs = manual || DateTime.UtcNow - lastSubsSent > TimeSpan.FromMinutes(60);
        while (true)
        {
            List<Dictionary<string, object?>> loot;
            List<Dictionary<string, object?>>? subs = null;
            long maxRowId;
            using (var con = new SqliteConnection(connString))
            {
                con.Open();
                (loot, maxRowId) = ReadLoot(con, cfg.LastRowId);
                if (loot.Count > 0 || sendSubs)
                    subs = ReadSubs(con);
            }

            if (loot.Count == 0 && subs == null)
                break;

            Status = $"送信中（{loot.Count}件）";
            await Post(new Dictionary<string, object?>
            {
                ["secret"] = cfg.Secret,
                ["loot"] = loot,
                ["subs"] = subs,
            });

            if (subs != null)
            {
                lastSubsSent = DateTime.UtcNow;
                sendSubs = false;
            }

            if (loot.Count > 0)
            {
                cfg.LastRowId = maxRowId;
                plugin.SaveConfig();
                total += loot.Count;
            }

            if (loot.Count < BatchSize)
                break;
        }

        LastSuccess = DateTime.UtcNow;
        Status = total > 0 ? $"送信済み（{total}件）" : "新しいログなし";
        return total;
    }

    private async Task Post(object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var res = await http.PostAsync(plugin.Config.WebAppUrl, content);
        var body = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode)
            throw new HttpRequestException($"HTTP {(int)res.StatusCode}");

        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("ok", out var ok) || !ok.GetBoolean())
        {
            var err = doc.RootElement.TryGetProperty("error", out var e) ? e.GetString() : body;
            throw new InvalidOperationException($"シート側のエラー：{err}");
        }
    }

    private (List<Dictionary<string, object?>> Rows, long MaxRowId) ReadLoot(SqliteConnection con, long lastRowId)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT l.rowid, l.Return, l.Sector, l.Rank, l.Surv, l.Ret, l.Fav,
                   l.PrimaryItem, l.PrimaryCount, l.PrimaryHQ,
                   l.AdditionalItem, l.AdditionalCount, l.AdditionalHQ,
                   f.CharacterName, f.World, f.FreeCompanyTag, s.Name
            FROM loot l
            LEFT JOIN freecompany f ON f.FreeCompanyId = l.FreeCompanyId
            LEFT JOIN submarine s ON s.FreeCompanyId = l.FreeCompanyId AND s.SubmarineId = l.SubmarineId
            WHERE l.rowid > $last
            ORDER BY l.rowid
            LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$last", lastRowId);
        cmd.Parameters.AddWithValue("$limit", BatchSize);

        var rows = new List<Dictionary<string, object?>>();
        var max = lastRowId;
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var rowId = r.GetInt64(0);
            max = Math.Max(max, rowId);
            var sector = (uint)r.GetInt64(2);
            var (sea, point) = SectorName(sector);
            rows.Add(new Dictionary<string, object?>
            {
                ["rowid"] = rowId,
                ["ret"] = r.GetInt64(1),
                ["char"] = Str(r, 13),
                ["world"] = Str(r, 14),
                ["fc"] = Str(r, 15),
                ["sub"] = Str(r, 16),
                ["rank"] = r.GetInt64(3),
                ["sea"] = sea,
                ["sector"] = point,
                ["surv"] = r.GetInt64(4),
                ["retr"] = r.GetInt64(5),
                ["fav"] = r.GetInt64(6),
                ["items"] = new[]
                {
                    ItemInfo((uint)r.GetInt64(7), r.GetInt64(8), r.GetInt64(9) != 0, "主"),
                    ItemInfo((uint)r.GetInt64(10), r.GetInt64(11), r.GetInt64(12) != 0, "追加"),
                }.Where(x => x != null).ToArray(),
            });
        }

        return (rows, max);
    }

    private static string Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? string.Empty : r.GetString(i);

    private static Dictionary<string, object?>? ItemInfo(uint id, long count, bool hq, string kind)
    {
        if (id == 0 || count == 0)
            return null;

        var name = id.ToString();
        uint npc = 0;
        var marketable = false;
        if (Plugin.DataManager.GetExcelSheet<Item>().TryGetRow(id, out var item))
        {
            name = item.Name.ExtractText();
            npc = item.PriceLow;
            marketable = item.ItemSearchCategory.RowId > 0;
        }

        return new Dictionary<string, object?>
        {
            ["id"] = id,
            ["name"] = name,
            ["count"] = count,
            ["hq"] = hq,
            ["npc"] = npc,
            ["mb"] = marketable,
            ["kind"] = kind,
        };
    }

    private static (string Sea, string Point) SectorName(uint sector)
    {
        if (!Plugin.DataManager.GetExcelSheet<SubmarineExploration>().TryGetRow(sector, out var s))
            return ("?", sector.ToString());
        var sea = s.Map.ValueNullable?.Name.ExtractText() ?? "?";
        return (sea, $"{s.Location.ExtractText()} {s.Destination.ExtractText()}");
    }

    private static int SectorRankReq(uint sector) =>
        Plugin.DataManager.GetExcelSheet<SubmarineExploration>().TryGetRow(sector, out var s) ? s.RankReq : 0;

    private static string SectorLetter(uint sector) =>
        Plugin.DataManager.GetExcelSheet<SubmarineExploration>().TryGetRow(sector, out var s) ? s.Location.ExtractText() : "?";

    private static string SeaName(uint sector) => SectorName(sector).Sea;

    private List<Dictionary<string, object?>> ReadSubs(SqliteConnection con)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT f.CharacterName, f.World, f.FreeCompanyTag, s.Name, s.Rank, s.Route,
                   s.Hull, s.Stern, s.Bow, s.Bridge,
                   s.HullDurability, s.SternDurability, s.BowDurability, s.BridgeDurability, s.Return
            FROM submarine s
            LEFT JOIN freecompany f ON f.FreeCompanyId = s.FreeCompanyId
            ORDER BY f.CharacterName, s.SubmarineId
            """;
        var list = new List<Dictionary<string, object?>>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var parts = new[] { r.GetInt32(6), r.GetInt32(7), r.GetInt32(8), r.GetInt32(9) };
            var durs = new[] { r.GetInt32(10), r.GetInt32(11), r.GetInt32(12), r.GetInt32(13) };
            var route = r.IsDBNull(5) ? Array.Empty<uint>() : MsgPack.ReadUIntArray((byte[])r[5]);

            int? left = null;
            if (route.Length > 0)
            {
                left = int.MaxValue;
                for (var i = 0; i < 4; i++)
                {
                    var dmg = route.Sum(sec => (335 + SectorRankReq(sec) - PartRankOf(parts[i])) * 7);
                    left = Math.Min(left.Value, durs[i] / Math.Max(1, dmg));
                }
            }

            list.Add(new Dictionary<string, object?>
            {
                ["char"] = Str(r, 0),
                ["world"] = Str(r, 1),
                ["fc"] = Str(r, 2),
                ["sub"] = Str(r, 3),
                ["rank"] = r.GetInt32(4),
                ["build"] = string.Join("・", parts.Select(PartClassOf)),
                ["route"] = route.Length == 0 ? "待機中" : $"{SeaName(route[0])} {string.Concat(route.Select(SectorLetter))}",
                ["ret"] = r.IsDBNull(14) ? 0 : r.GetInt64(14),
                ["dur"] = Math.Round(durs.Min() / 30000.0, 3),
                ["left"] = left,
            });
        }

        return list;
    }

    private static string PartClassOf(int id) => id is >= 1 and <= 40 ? PartClass[(id - 1) / 4] : "?";
    private static int PartRankOf(int id) => id is >= 1 and <= 40 ? PartRank[(id - 1) / 4] : 1;

    public void Dispose() => http.Dispose();
}

/// <summary>SubmarineTracker が Route 列に入れている MessagePack の uint 配列だけを読む。</summary>
internal static class MsgPack
{
    public static uint[] ReadUIntArray(byte[] b)
    {
        if (b.Length == 0) return [];
        var pos = 0;
        int count;
        var head = b[pos++];
        if (head is >= 0x90 and <= 0x9f) count = head & 0x0f;
        else if (head == 0xdc) { count = (b[pos] << 8) | b[pos + 1]; pos += 2; }
        else if (head == 0xc0) return [];
        else throw new FormatException($"Route の形式が想定外です（0x{head:x2}）");

        var result = new uint[count];
        for (var i = 0; i < count; i++)
        {
            var t = b[pos++];
            result[i] = t switch
            {
                <= 0x7f => t,
                0xcc => b[pos++],
                0xcd => (uint)((b[pos++] << 8) | b[pos++]),
                0xce => (uint)((b[pos++] << 24) | (b[pos++] << 16) | (b[pos++] << 8) | b[pos++]),
                _ => throw new FormatException($"Route の値が想定外です（0x{t:x2}）"),
            };
        }

        return result;
    }
}
