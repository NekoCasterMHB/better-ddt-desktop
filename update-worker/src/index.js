// Better DDT Desktop 版本管理 Worker
//   GET  /version                 最新版本 JSON（程序更新检测用）
//   GET  /latest                  固定的最新版直链（永远指向当前最新 exe）
//   GET  /download                302/直出最新 exe
//   GET  /download/<v>            指定版本
//   GET  /                        极简管理页（上传/改版本，需 token）
//   PUT  /upload?v=0.8.1&notes=   上传 exe 到 R2 并设为最新（Header: X-Upload-Token）
//   PUT  /release                 只改最新版本信息（外链模式：{"version","url","notes"}）
//
// R2 对象布局：
//   meta/latest.json                      {"version","url","key","notes","publishedAt"}
//   BetterDDTDesktop-v<版本>.exe           安装包本体

const EXE_PREFIX = "BetterDDTDesktop-";
const META_KEY = "meta/latest.json";
const LATEST_FILENAME = "BetterDDTDesktop-latest.exe";
// Android 端：同一 Worker，路径 /android/* 区分，R2 前缀 android/
const ANDROID_APK_PREFIX = "android/BetterDDT-android-";
const ANDROID_META_KEY = "android/meta/latest.json";

function json(data, status = 200) {
  return new Response(JSON.stringify(data, null, 2), {
    status,
    headers: { "Content-Type": "application/json; charset=utf-8", "Access-Control-Allow-Origin": "*" },
  });
}

function html(body, status = 200) {
  return new Response(body, { status, headers: { "Content-Type": "text/html; charset=utf-8" } });
}

// exe 下载响应：固定 Content-Length，禁止缓存，避免 /latest 拿到旧包
function exeResponse(obj, filename) {
  return new Response(obj.body, {
    headers: {
      "Content-Type": "application/octet-stream",
      "Content-Disposition": 'attachment; filename="' + filename + '"',
      "Content-Length": String(obj.size),
      "Cache-Control": "no-store",
    },
  });
}

async function readMeta(env) {
  const obj = await env.BUCKET.get(META_KEY);
  if (!obj) return { version: "", url: "", key: "", notes: "", publishedAt: "" };
  try { return await obj.json(); } catch { return { version: "", url: "", key: "", notes: "", publishedAt: "" }; }
}

async function readMetaKey(env, key) {
  const obj = await env.BUCKET.get(key);
  if (!obj) return { version: "", url: "", key: "", notes: "", publishedAt: "" };
  try { return await obj.json(); } catch { return { version: "", url: "", key: "", notes: "", publishedAt: "" }; }
}

function apkKey(version) {
  return ANDROID_APK_PREFIX + "v" + String(version).replace(/^v/, "") + ".apk";
}

function apkResponse(obj, key) {
  return new Response(obj.body, {
    headers: {
      "Content-Type": "application/vnd.android.package-archive",
      "Content-Disposition": 'attachment; filename="' + key + '"',
      "Content-Length": String(obj.size),
    },
  });
}

function authorized(request, env) {
  const token = request.headers.get("X-Upload-Token") || "";
  return token.length > 0 && token === (env.UPLOADER_TOKEN || "");
}

function exeKey(version) {
  return EXE_PREFIX + "v" + String(version).replace(/^v/, "") + ".exe";
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const path = url.pathname.replace(/\/+$/, "") || "/";

    // ---------- Android 端（路径区分，与桌面端共用同一 Worker / R2 桶） ----------
    if (request.method === "GET" && path === "/android/version") {
      const meta = await readMetaKey(env, ANDROID_META_KEY);
      return json({
        version: meta.version,
        url: meta.url,
        notes: meta.notes,
        publishedAt: meta.publishedAt,
      });
    }

    if (request.method === "GET" && (path === "/android/download" || path === "/android/download/latest")) {
      const meta = await readMetaKey(env, ANDROID_META_KEY);
      if (meta.key) {
        const obj = await env.BUCKET.get(meta.key);
        if (obj) return apkResponse(obj, meta.key);
      }
      if (meta.url) return Response.redirect(meta.url, 302);
      return json({ error: "没有可用的 Android 版本" }, 404);
    }

    if (request.method === "GET" && path.startsWith("/android/download/")) {
      const v = path.split("/")[3];
      const key = apkKey(v);
      const obj = await env.BUCKET.get(key);
      if (!obj) return json({ error: "版本不存在: " + v }, 404);
      return apkResponse(obj, key);
    }

    if (request.method === "PUT" && (path === "/android/upload" || path === "/android/release")) {
      if (!authorized(request, env)) return json({ error: "token 无效" }, 401);

      if (path === "/android/upload") {
        const version = (url.searchParams.get("v") || "").replace(/^v/, "");
        const notes = url.searchParams.get("notes") || "";
        if (!version) return json({ error: "缺少 ?v=版本号" }, 400);
        const key = apkKey(version);
        const body = await request.arrayBuffer();
        if (body.byteLength < 1024) return json({ error: "请求体不像安装包（太小）" }, 400);
        await env.BUCKET.put(key, body, {
          httpMetadata: { contentType: "application/vnd.android.package-archive" },
        });
        const meta = {
          version,
          url: url.origin + "/android/download/" + version,
          key,
          notes,
          publishedAt: new Date().toISOString(),
        };
        await env.BUCKET.put(ANDROID_META_KEY, JSON.stringify(meta), {
          httpMetadata: { contentType: "application/json" },
        });
        return json({ ok: true, meta });
      }

      let body;
      try { body = await request.json(); }
      catch { return json({ error: "body 不是 JSON" }, 400); }
      if (!body.version) return json({ error: "缺少 version" }, 400);
      const meta = {
        version: String(body.version).replace(/^v/, ""),
        url: body.url || (url.origin + "/android/download/" + String(body.version).replace(/^v/, "")),
        key: body.key || "",
        notes: body.notes || "",
        publishedAt: new Date().toISOString(),
      };
      await env.BUCKET.put(ANDROID_META_KEY, JSON.stringify(meta), {
        httpMetadata: { contentType: "application/json" },
      });
      return json({ ok: true, meta });
    }

    // ---------- 公开接口 ----------
    if (request.method === "GET" && path === "/version") {
      const meta = await readMeta(env);
      return json({
        version: meta.version,
        url: meta.url,
        notes: meta.notes,
        publishedAt: meta.publishedAt,
      });
    }

    // 固定不变的最新版直链：README / 发版说明里只引用这一个地址
    //   https://ddt-update.orange-trees.com/latest
    if (request.method === "GET" && (path === "/latest" || path === "/latest.exe" || path === "/download/latest.exe")) {
      const meta = await readMeta(env);
      if (meta.key) {
        const obj = await env.BUCKET.get(meta.key);
        if (obj) return exeResponse(obj, LATEST_FILENAME);
      }
      if (meta.url) return Response.redirect(meta.url, 302);
      return json({ error: "没有可用版本" }, 404);
    }

    if (request.method === "GET" && (path === "/download" || path === "/download/latest")) {
      const meta = await readMeta(env);
      if (meta.key) {
        const obj = await env.BUCKET.get(meta.key);
        if (obj) return exeResponse(obj, meta.key);
      }
      if (meta.url) return Response.redirect(meta.url, 302);
      return json({ error: "没有可用版本" }, 404);
    }

    if (request.method === "GET" && path.startsWith("/download/")) {
      const v = path.split("/")[2];
      const key = exeKey(v);
      const obj = await env.BUCKET.get(key);
      if (!obj) return json({ error: "版本不存在: " + v }, 404);
      return exeResponse(obj, key);
    }

    // ---------- 管理页 ----------
    if (request.method === "GET" && path === "/") {
      const meta = await readMeta(env);
      return html(adminPage(meta));
    }

    // ---------- 管理接口（token 鉴权） ----------
    if (request.method === "PUT" && (path === "/upload" || path === "/release")) {
      if (!authorized(request, env)) return json({ error: "token 无效" }, 401);

      if (path === "/upload") {
        const version = (url.searchParams.get("v") || "").replace(/^v/, "");
        const notes = url.searchParams.get("notes") || "";
        if (!version) return json({ error: "缺少 ?v=版本号" }, 400);
        const key = exeKey(version);
        const body = await request.arrayBuffer();
        if (body.byteLength < 1024) return json({ error: "请求体不像安装包（太小）" }, 400);
        await env.BUCKET.put(key, body, {
          httpMetadata: { contentType: "application/octet-stream" },
        });
        const meta = {
          version,
          url: url.origin + "/download/" + version,
          key,
          notes,
          publishedAt: new Date().toISOString(),
        };
        await env.BUCKET.put(META_KEY, JSON.stringify(meta), {
          httpMetadata: { contentType: "application/json" },
        });
        return json({ ok: true, meta });
      }

      // /release：外链模式（不存 R2，直接指到 GitHub Release 之类）
      let body;
      try { body = await request.json(); }
      catch { return json({ error: "body 不是 JSON" }, 400); }
      if (!body.version) return json({ error: "缺少 version" }, 400);
      const meta = {
        version: String(body.version).replace(/^v/, ""),
        url: body.url || "",
        key: "",
        notes: body.notes || "",
        publishedAt: new Date().toISOString(),
      };
      await env.BUCKET.put(META_KEY, JSON.stringify(meta), {
        httpMetadata: { contentType: "application/json" },
      });
      return json({ ok: true, meta });
    }

    return json({ error: "not found", path }, 404);
  },
};

function adminPage(meta) {
  const cur = meta.version
    ? "当前版本：<b>" + meta.version + "</b>　发布时间：" + (meta.publishedAt || "-") +
      (meta.key ? "　R2: " + meta.key : meta.url ? "　外链: " + meta.url : "")
    : "当前：<b>尚未发布任何版本</b>";
  return html(`<!doctype html><html lang="zh"><head><meta charset="utf-8">
<title>Better DDT Desktop 更新管理</title>
<style>
  body{font-family:"Microsoft YaHei UI",sans-serif;background:#20232e;color:#e8ecf4;max-width:720px;margin:40px auto;padding:0 20px}
  h1{font-size:20px} .card{background:#2a2e3c;border-radius:8px;padding:16px 20px;margin-bottom:16px}
  input,textarea{width:100%;box-sizing:border-box;margin:4px 0;padding:8px;border-radius:6px;border:1px solid #444;background:#1a1d26;color:#eee}
  button{padding:10px 18px;border:0;border-radius:6px;background:#3b76f0;color:#fff;cursor:pointer;font-size:14px}
  #log{white-space:pre-wrap;color:#9fb0c8;font-size:13px}
  b{color:#8fd0ff}
</style></head><body>
<h1>Better DDT Desktop · 更新管理</h1>
<div class="card">${cur}</div>

<div class="card">
  <h3>上传新版本（exe 存入 R2）</h3>
  <input id="token" placeholder="UPLOADER_TOKEN">
  <input id="ver" placeholder="版本号，如 0.8.2">
  <input id="notes" placeholder="更新说明（可空）">
  <input id="file" type="file">
  <button onclick="up()">上传并设为最新</button>
</div>

<div class="card">
  <h3>只改版本信息（外链模式）</h3>
  <input id="ver2" placeholder="版本号">
  <input id="url2" placeholder="下载页/直链 URL">
  <textarea id="notes2" placeholder="说明（可空）"></textarea>
  <button onclick="rel()">保存</button>
</div>

<div id="log"></div>
<script>
const log = m => document.getElementById("log").textContent = m + "\\n" + document.getElementById("log").textContent;
async function up() {
  const t = document.getElementById("token").value;
  const v = document.getElementById("ver").value.trim().replace(/^v/, "");
  const f = document.getElementById("file").files[0];
  if (!v || !f) { log("需要版本号和文件"); return; }
  log("上传中… " + f.name + " (" + Math.round(f.size / 1048576) + " MB)");
  const qs = "/upload?v=" + encodeURIComponent(v) + "&notes=" + encodeURIComponent(document.getElementById("notes").value);
  try {
    const r = await fetch(qs, { method: "PUT", headers: { "X-Upload-Token": t }, body: f });
    const j = await r.json();
    log("HTTP " + r.status + " " + JSON.stringify(j));
  } catch (e) { log("失败: " + e); }
}
async function rel() {
  const t = document.getElementById("token").value;
  try {
    const r = await fetch("/release", { method: "PUT", headers: { "X-Upload-Token": t, "Content-Type": "application/json" },
      body: JSON.stringify({ version: document.getElementById("ver2").value, url: document.getElementById("url2").value, notes: document.getElementById("notes2").value }) });
    log("HTTP " + r.status + " " + JSON.stringify(await r.json()));
  } catch (e) { log("失败: " + e); }
}
</script></body></html>`);
}
