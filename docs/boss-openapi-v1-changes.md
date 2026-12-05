# DDT Boss 开放接口 v1 接入改动总结

> 时间：2026-12-06
> 依据：《DDT Boss 登录器开放接口文档与接入指南（v1）》
> 版本：0.11.35（未提交、未发版）
> 涉及文件：`src/DDTDesktop/BossClient.cs`、`src/DDTDesktop/BossShopPanel.cs`、`src/DDTDesktop/BossDialogs.cs`

本文记录自收到接口文档以来，登录器在「购买 Boss」功能上补齐的接口能力、交互流程，以及测试反馈后的 UI 调整。

---

## 1. 接口层（BossClient.cs）

### 1.1 下单支持代售（consignment）

`CreateOrder` 新增重载：

- 平台单：`fulfillment_mode` 省略（传 `null`），不使用 `expected_price`；
- 代售单：显式传 `fulfillment_mode="consignment"` 与 `expected_price`。

```csharp
CreateOrder(channel, roomNo, password, requestId,
            fulfillmentMode, expectedPrice)
```

### 1.2 错误响应体与代售价变

`BossApiException` 新增：

- `Body`：保留错误响应 JSON；
- `CurrentPrice`：读取 `409 CONSIGNMENT_PRICE_CHANGED` 返回的 `current_price`。

错误文案统一按 `message → error → "请求失败，请稍后重试"` 读取，业务分支严格使用 `error_code`。

### 1.3 Token 注销

- 新增 `RevokeToken(token)`：使用指定 Token 调用 `auth/logout`，不读写本地状态，避免与重新登录竞争；
- 「切换账号」时先清本地 Token，再把旧 Token 交给后台线程吊销，网络失败不影响切号。

### 1.4 request_id 幂等规则

- 新下单生成 UUID；
- 仅「同一区服 + 频道 + 房间 + 密码 + 履约模式 + 价格」的网络超时重试复用原 `request_id`；
- 换房间、换模式、价变二次确认后重新下单均生成新 UUID。

---

## 2. 账户与区服面板（BossShopPanel.cs）

### 2.1 `/me` 字段解析

新增并展示：

- `points.available` / `points.paid_available` / `points.gift_remaining`；
- `availability.can_order` / `status_text` / `ready_slots`；
- `consignment.can_order` / `lowest_price` / `status_text`；
- `concurrency.active_launcher_orders` / `max_launcher_orders`；
- `links.recharge_url` / `transfer_url`。

切换区服复用同一 Token，直接刷新 `/me` 与订单列表，无需重新登录。

### 2.2 履约模式判定

```text
第三方（代售）模式 =
    availability.can_order == false
 && consignment.can_order == true
 && consignment.lowest_price > 0
```

- 平台单门禁：`availability.can_order && available >= pricing.base_price`；
- 第三方单门禁：`paid_available >= consignment.lowest_price`；
- 金额门槛不满足时按钮可点，点击后弹「去充值 / 跨区转积分」引导框（外链系统浏览器，登录器内不做支付/转账表单）。

### 2.3 账号卡

| 场景 | 大数字 | 小字 |
| --- | --- | --- |
| 平台可下单 | `可用积分`（`points.available`） | `付费积分 X · 赠金 Y` |
| 平台售罄（第三方模式） | `付费积分`（`points.paid_available`） | `赠金 X（不可用于第三方）`（8.5pt） |

- 邀请码展示与复制入口已按测试反馈移除；登录时携带渠道邀请码的逻辑保留（可用于绑定渠道）。

### 2.4 库存 / 第三方状态

- 状态行显示平台第一方状态：`平台：可立即接单（余量 N）` / `平台：今日库存已售罄`（售罄红色）；
- 售罄且第三方可下单时，下方新增一行蓝色提示：`付费积分下单已开启`；
- 已移除此前的琥珀色「平台暂停接单 · 已切换代售履约」提示条及第三方最低价展示（测试反馈要求删除），主界面不再展示第三方价格。

### 2.5 定期刷新与轮询

- 面板可见时每 60 秒刷新一次 `/me`（库存/并发/第三方可下单状态）与公开余量接口；
- 面板关闭（不可见）时停止订单轮询，再次打开时重新拉取在途订单；
- 订单轮询间隔 1.6 秒，`is_terminal=true` 立即停止并刷新 `/me`。

### 2.6 订单卡片

- 显示订单号、状态、频道-房间、履约来源（`平台` / `代售 X分`）、副本、`stage_text`；
- 可取消阶段（`can_cancel=true`）的引导文案用琥珀色加粗，提醒移交房主；
- 「取消订单」仅在 `can_cancel=true` 时可用，`409 ORDER_NOT_CANCELLABLE` 时提示并刷新；
- 修正卡片宽度变化时右侧控件（状态/取消按钮）的右对齐。

---

## 3. 下单流程

### 3.1 点击「付费积分下单」

- 不在主界面查询第三方价格，也不显示「正在查询代售价格…」；
- 点击后后台静默请求 `/me` 询价，使用最新 `consignment.lowest_price` 打开下单模态框；
- 若询价发现平台已恢复接单，自动切回平台模式。

### 3.2 下单模态框

平台单：

```text
平台第一方：预估实扣 X 分（按 Y 分预占）
```

第三方单：

```text
代售履约：当前每单 X 积分
仅限充值/寄售付费积分，当前付费积分 Y
```

- 已删除「最低 X 分 / 单（无折扣）」的描述行；
- 提交按钮：`提交订单` / `确认付费积分下单`，按钮始终水平居中；
- 第三方模式下提交前校验 `paid_available >= 当前每单价格`，不足时提示充值/转区。

### 3.3 下单响应与异常处理

| error_code / 情况 | 处理 |
| --- | --- |
| `CONSIGNMENT_PRICE_CHANGED` | 弹窗展示最新 `current_price`，二次确认后生成新 UUID 重下 |
| `CONSIGNMENT_FIRST_PARTY_AVAILABLE` | 提示并刷新 `/me`，切回平台模式 |
| `INSUFFICIENT_POINTS` | 弹「去充值 / 跨区转积分」引导 |
| `CONSIGNMENT_PAID_ONLY` | 展示当前付费积分与每单价格，引导充值/转区 |
| `DUPLICATE_ROOM_ORDER` | 提示勿重复下单并刷新 |
| `LAUNCHER_CONCURRENCY_EXCEEDED` | 展示服务端提示并刷新 |
| `BOSS_CAPACITY_EXHAUSTED` / `CONSIGNMENT_*` | 展示提示并刷新 `/me` |
| `401 UNAUTHORIZED` | 清 Token 回登录页 |
| `401 SESSION_REPLACED` | 提示「该账号登录器在线设备已达上限（最多 3 台），本设备已下线」，清 Token 回登录页 |
| 网络超时（无 HTTP 响应） | 保留 `request_id`，允许原样重试 |

---

## 4. 历史订单（BossDialogs.cs）

分页展示当前区服订单，新增：

- 履约来源：`平台` / `代售 X分`；
- 来源渠道：`launcher 登录器` / `web 网页` / `qq_bot QQ群` / `game_chat 游戏内`；
- 失败原因（有 `failure_message` 时）；
- 保留时间、频道-房间、状态、副本/难度、实扣积分。

---

## 5. 测试反馈后的 UI 迭代（按时间顺序）

1. 取消账号卡「邀请码 + 复制」显示。
2. 平台售罄时账号卡大数字改为付费积分，小字改为「赠金 X（不可用于第三方）」。
3. 删除黄色代售提示条和「平台暂停接单 · 已切换代售履约」文字。
4. 新增蓝色提示行「付费积分下单已开启」。
5. 下单按钮文案：`代售下单` → `第三方下单` → **`付费积分下单`**；弹窗标题、确认按钮同步。
6. 按钮不再显示消耗价格。
7. 点击第三方下单后先询价，弹窗展示「当前每单 X 积分」。
8. 下单框按钮始终水平居中。
9. 赠金提示文字字号 7.5 → 8.5。
10. 移除主界面「正在查询代售价格…」状态；仅点击下单时静默查询。

---

## 6. 验证与交付

- 使用 .NET Framework 4.0 `csc.exe`（x86）编译，0 错误（仅项目原有警告）；
- 单文件版打包（内嵌 CEF/CefSharp/Flash/VC++ 运行库）约 88.5 MB；
- 测试产物覆盖到桌面：`C:\Users\meng\Desktop\BetterDDTDesktop.exe`；
- 便携测试目录：`dist\release\BetterDDTDesktop-v0.11.35-portable\`；
- 未修改版本号，未提交、未推送、未发版。

---

## 7. 未实现 / 说明

- **频道/房间号自动回填**：当前客户端没有读取游戏内房间信息的通道（Flash 画面仅用于准备/开始取色），因此继续沿用上次下单的频道/房间记忆，未做自动回填。
- **Token 存储**：仍为本机 `Data\boss_token.txt` 明文文件，未改 DPAPI；如需「安全存储」合规，可作为后续独立改动。
- **公开余量接口**：平台余量进度条仍使用各区官网公开接口（不登录、不带 `X-Launcher-App`），与文档的 `availability` 并行展示；文档接口用于下单门禁。
