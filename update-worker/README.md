# Better DDT Desktop 更新服务（Cloudflare Worker + R2）

大陆可直连的版本检测 / 安装包分发服务。免费额度：Worker 10 万请求/天，R2 10GB 存储 + 免费出站流量（走 Cloudflare，不计流费）。

## 接口

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/version` | 最新版本 JSON `{version,url,notes,publishedAt}`（程序更新检测用） |
| GET | `/latest` | **固定最新版直链**，永远指向当前最新 exe（固定文件名 `BetterDDTDesktop-latest.exe`） |
| GET | `/download` | 最新 exe（R2 直出，带 Content-Disposition） |
| GET | `/download/<版本>` | 指定版本 exe |
| GET | `/` | 极简管理页（上传 / 改版本信息） |
| PUT | `/upload?v=0.8.2&notes=…` | 上传 exe 到 R2 并设为最新（Header `X-Upload-Token`） |
| PUT | `/release` | 外链模式改版本信息（JSON：version/url/notes） |

固定直链（README / 发版说明统一用这个）：

```
https://ddt-update.orange-trees.com/latest
```

`/latest`、`/latest.exe`、`/download/latest.exe` 等价，始终返回最新版，不随版本号变化。

R2 对象布局：`BetterDDTDesktop-v<版本>.exe` + `meta/latest.json`。

## 部署步骤（一次性）

```bash
cd update-worker
npx wrangler login                 # 浏览器授权 Cloudflare 账号
npx wrangler r2 bucket create better-ddt-releases
npx wrangler secret put UPLOADER_TOKEN   # 输入一个自定义长随机串（管理鉴权用）
# 编辑 wrangler.toml：把 update.your-domain.com 换成你的子域名
npx wrangler deploy
```

自定义域名要求：域名已托管在同一个 Cloudflare 账号（NS 方式接入）。`wrangler deploy`
会按 `routes.custom_domain` 自动绑定并签证书，无需手动配置。

## 发版时更新

```bash
curl -X PUT "https://update.your-domain.com/upload?v=0.8.2&notes=说明" \
     -H "X-Upload-Token: <你的token>" --data-binary @dist/release/BetterDDTDesktop-v0.8.2.exe
```

或打开管理页 `https://update.your-domain.com/` 网页上传。

## 程序侧

`UpdateCheck.cs` 的源顺序（已预留）：Worker `/version` → Gitee `version.json` → 静默。
Worker 上线并验证后，把 Worker 域名放到第一优先级即可。

## Android 端（同一 Worker，路径区分）

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/android/version` | `{version,url,notes,publishedAt}` |
| GET | `/android/download` / `/android/download/<版本>` | APK（R2 直出） |
| PUT | `/android/upload?v=1.0.1&notes=…` | 小文件/调试用（Workers 请求体上限约 100MB，282MB 的 APK 请直接写 R2） |
| PUT | `/android/release` | 只改版本信息（`{version,key,url,notes}`） |

R2 对象布局：`android/BetterDDT-android-v<版本>.apk` + `android/meta/latest.json`。

发版推荐用本仓库脚本（自动 wrangler 直传 + 更新 meta）：

```bash
python tools/publish_update.py --version 1.0.1 --notes "更新说明"
```
