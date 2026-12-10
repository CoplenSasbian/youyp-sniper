// 从 ByMykel/CSGO-API 中文数据集生成精简目录 data/catalog.json
// 用法： node tools/build-catalog.js   （需要能访问 raw.githubusercontent.com）
const fs = require("fs");
const path = require("path");
const URL = "https://raw.githubusercontent.com/ByMykel/CSGO-API/main/public/api/zh-CN/skins.json";
const rarityMap = { "非凡": "违禁", "隐秘级": "隐秘" };
const skipCats = /^(贴纸|印花|喷漆|音乐盒|收藏品|容器|钥匙|工具|纪念品)$/;

(async () => {
  const res = await fetch(URL, { signal: AbortSignal.timeout(60000) });
  if (!res.ok) throw new Error("HTTP " + res.status);
  const raw = await res.json();
  const out = [];
  for (const s of raw) {
    if (!s.name || !s.weapon) continue;
    const cat = (s.category && s.category.name) || "";
    if (!cat || skipCats.test(cat)) continue;
    const rar = ((s.rarity && s.rarity.name) || "").replace(/级$/, "");
    out.push({ n: s.name, w: s.weapon.name || "", c: cat, r: rarityMap[rar] || rar, i: s.image || "" });
  }
  out.sort((a, b) => a.n.localeCompare(b.n, "zh"));
  const dst = path.join(__dirname, "..", "data", "catalog.json");
  fs.mkdirSync(path.dirname(dst), { recursive: true });
  fs.writeFileSync(dst, JSON.stringify(out));
  console.log("wrote " + out.length + " skins -> " + dst + " (" + fs.statSync(dst).size + " bytes)");
})();
