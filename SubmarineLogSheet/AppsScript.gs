/**
 * 潜水艦ログ受け取り用 Apps Script（Googleスプレッドシートの「拡張機能 > Apps Script」に貼る）
 * 1. 下の SECRET を好きな文字列に変える（プラグインの「合言葉」と同じにする）
 * 2. 関数 setup を一度実行（シート作成と相場更新の時間トリガー登録）
 * 3. 「デプロイ > 新しいデプロイ > ウェブアプリ」：実行ユーザー＝自分、アクセス＝全員 → URLをプラグインへ
 */
const SECRET = 'ここを好きな合言葉に変える';
const TAX = 0.95; // マーケット販売時の税（5%）

const LOG = '取得ログ';
const SUBS = '潜水艦一覧';
const SUM = '集計';
const PRICE = '相場';

const LOG_HEADER = ['帰還日時', 'キャラ', 'ワールド', 'FC', '艦', 'ランク', '海域', 'セクター',
  'アイテム', '個数', 'HQ', 'マーケット', 'NPC単価', '相場単価', '金額', '主/追加', 'アイテムID', 'rowid'];
const SUBS_HEADER = ['キャラ', 'ワールド', 'FC', '艦', 'ランク', '構成', 'ルート', '帰還予定', '状態', '最低耐久', '修理まで（航海）', '更新'];

function doPost(e) {
  const lock = LockService.getScriptLock();
  lock.waitLock(30000);
  try {
    const d = JSON.parse(e.postData.contents);
    if (d.secret !== SECRET) return out_({ ok: false, error: '合言葉が違います' });
    const ss = SpreadsheetApp.getActiveSpreadsheet();
    const added = appendLoot_(ss, d.loot || []);
    if (d.subs) writeSubs_(ss, d.subs);
    return out_({ ok: true, added: added });
  } catch (err) {
    return out_({ ok: false, error: String(err) });
  } finally {
    lock.releaseLock();
  }
}

function out_(o) {
  return ContentService.createTextOutput(JSON.stringify(o)).setMimeType(ContentService.MimeType.JSON);
}

function sheet_(ss, name, header) {
  let sh = ss.getSheetByName(name);
  if (!sh) {
    sh = ss.insertSheet(name);
    if (header) {
      sh.getRange(1, 1, 1, header.length).setValues([header]).setFontWeight('bold').setBackground('#f3f3f3');
      sh.setFrozenRows(1);
    }
  }
  return sh;
}

function appendLoot_(ss, loot) {
  const sh = sheet_(ss, LOG, LOG_HEADER);
  // 同じ rowid を二重に書かない
  const last = sh.getLastRow();
  const seen = new Set();
  if (last > 1) sh.getRange(2, 18, last - 1, 1).getValues().forEach(r => seen.add(String(r[0])));
  const rows = [];
  loot.forEach(l => {
    if (seen.has(String(l.rowid))) return;
    (l.items || []).forEach(it => {
      rows.push([new Date(l.ret * 1000), l.char, l.world, l.fc, l.sub, l.rank, l.sea, l.sector,
        it.name, it.count, it.hq, it.mb, it.npc, '', '', it.kind, it.id, l.rowid]);
    });
  });
  if (!rows.length) return 0;
  const start = sh.getLastRow() + 1;
  sh.getRange(start, 1, rows.length, rows[0].length).setValues(rows);
  // 相場単価・金額は数式（相場シートから引く）
  const n = rows.length;
  sh.getRange(start, 14, n, 1).setFormulaR1C1('=IF(RC12, IFERROR(VLOOKUP(RC3&"|"&RC17, \'' + PRICE + '\'!C1:C2, 2, FALSE), 0), "")');
  sh.getRange(start, 15, n, 1).setFormulaR1C1('=IF(RC12, RC10*N(RC14)*' + TAX + ', RC10*RC13)');
  sh.getRange(start, 1, n, 1).setNumberFormat('yyyy/mm/dd hh:mm');
  sh.getRange(start, 13, n, 3).setNumberFormat('#,##0');
  return loot.length;
}

function writeSubs_(ss, subs) {
  const sh = sheet_(ss, SUBS, SUBS_HEADER);
  const now = new Date();
  const rows = subs.map(s => {
    const ret = s.ret ? new Date(s.ret * 1000) : '';
    let state = s.route === '待機中' ? '待機中' : (ret && ret <= now ? '帰還済み' : '航海中');
    if (s.left === 0) state = (state === '帰還済み' ? '要修理' : '要修理（帰還後）');
    return [s.char, s.world, s.fc, s.sub, s.rank, s.build, s.route, ret, state, s.dur, s.left === null ? '' : s.left, now];
  });
  const max = sh.getMaxRows();
  if (max > 1) sh.getRange(2, 1, max - 1, SUBS_HEADER.length).clearContent();
  if (!rows.length) return;
  sh.getRange(2, 1, rows.length, SUBS_HEADER.length).setValues(rows);
  sh.getRange(2, 8, rows.length, 1).setNumberFormat('m/d hh:mm');
  sh.getRange(2, 10, rows.length, 1).setNumberFormat('0%');
  sh.getRange(2, 12, rows.length, 1).setNumberFormat('m/d hh:mm');
}

/** 一度だけ実行：シートを用意し、6時間ごとの相場更新を登録する */
function setup() {
  const ss = SpreadsheetApp.getActiveSpreadsheet();
  sheet_(ss, LOG, LOG_HEADER);
  sheet_(ss, SUBS, SUBS_HEADER);
  const p = sheet_(ss, PRICE, ['ワールド|アイテムID', '相場単価', 'アイテム', '更新']);
  const sum = sheet_(ss, SUM, null);
  sum.clear();
  sum.getRange('A1:F1').setValues([['キャラ', '直近7日の稼ぎ', '1日平均', '直近30日の稼ぎ', '1日平均（30日）', '直近7日の航海数']])
    .setFontWeight('bold').setBackground('#f3f3f3');
  const L = "'" + LOG + "'!";
  sum.getRange('A2').setFormula('=SORT(UNIQUE(FILTER(' + L + 'B2:B, ' + L + 'B2:B<>"")))');
  sum.getRange('B2').setFormula('=MAP(A2:A, LAMBDA(c, IF(c="", "", SUMIFS(' + L + 'O2:O, ' + L + 'B2:B, c, ' + L + 'A2:A, ">="&(NOW()-7)))))');
  sum.getRange('C2').setFormula('=MAP(B2:B, LAMBDA(v, IF(v="", "", v/7)))');
  sum.getRange('D2').setFormula('=MAP(A2:A, LAMBDA(c, IF(c="", "", SUMIFS(' + L + 'O2:O, ' + L + 'B2:B, c, ' + L + 'A2:A, ">="&(NOW()-30)))))');
  sum.getRange('E2').setFormula('=MAP(D2:D, LAMBDA(v, IF(v="", "", v/30)))');
  sum.getRange('F2').setFormula('=MAP(A2:A, LAMBDA(c, IF(c="", "", COUNTUNIQUEIFS(' + L + 'R2:R, ' + L + 'B2:B, c, ' + L + 'A2:A, ">="&(NOW()-7)))))');
  sum.getRange('B2:E200').setNumberFormat('#,##0');
  sum.setFrozenRows(1);
  ScriptApp.getProjectTriggers().filter(t => t.getHandlerFunction() === 'updatePrices').forEach(t => ScriptApp.deleteTrigger(t));
  ScriptApp.newTrigger('updatePrices').timeBased().everyHours(6).create();
  updatePrices();
}

/** 取得ログに出てきたマーケット品の相場を Universalis から取って「相場」シートに書く */
function updatePrices() {
  const ss = SpreadsheetApp.getActiveSpreadsheet();
  const log = sheet_(ss, LOG, LOG_HEADER);
  const p = sheet_(ss, PRICE, ['ワールド|アイテムID', '相場単価', 'アイテム', '更新']);
  const last = log.getLastRow();
  if (last < 2) return;
  const vals = log.getRange(2, 1, last - 1, 17).getValues();
  const byWorld = {};
  const names = {};
  vals.forEach(r => {
    if (r[11] !== true) return;
    const w = r[2], id = r[16];
    (byWorld[w] = byWorld[w] || new Set()).add(id);
    names[id] = r[8];
  });
  const rows = [];
  const now = new Date();
  Object.keys(byWorld).forEach(w => {
    const ids = Array.from(byWorld[w]);
    for (let i = 0; i < ids.length; i += 100) {
      const url = 'https://universalis.app/api/v2/aggregated/' + encodeURIComponent(w) + '/' + ids.slice(i, i + 100).join(',');
      const res = UrlFetchApp.fetch(url, { muteHttpExceptions: true });
      if (res.getResponseCode() !== 200) continue;
      JSON.parse(res.getContentText()).results.forEach(x => {
        const nq = x.nq || {};
        const avg = nq.averageSalePrice && nq.averageSalePrice.world && nq.averageSalePrice.world.price;
        const min = nq.minListing && nq.minListing.world && nq.minListing.world.price;
        const dcAvg = nq.averageSalePrice && nq.averageSalePrice.dc && nq.averageSalePrice.dc.price;
        let price = avg ? (min ? Math.min(avg, min) : avg) : (dcAvg || 0);
        rows.push([w + '|' + x.itemId, Math.round(price), names[x.itemId] || '', now]);
      });
      Utilities.sleep(300);
    }
  });
  const max = p.getMaxRows();
  if (max > 1) p.getRange(2, 1, max - 1, 4).clearContent();
  if (rows.length) {
    p.getRange(2, 1, rows.length, 4).setValues(rows);
    p.getRange(2, 2, rows.length, 1).setNumberFormat('#,##0');
  }
}
