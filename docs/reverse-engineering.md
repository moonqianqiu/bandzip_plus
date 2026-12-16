# Bandizip 密码管理器存储格式逆向记录

> 分析对象：本机安装的 Bandizip（`C:\Program Files\Bandizip\Bandizip.exe`，`VersionNo.ini` 中 `BuildNo = 94496`，标准版）。
> 分析时间：2026-12。工具：Python + `pefile` + `capstone` 静态反汇编。
> 目的：仅用于本机互操作（校验主密码、自动填充），不修改 Bandizip 程序与其数据。

## 1. 存储位置

- 注册表：`HKEY_CURRENT_USER\Software\Bandizip\passman`
- 值：`data`（`REG_SZ`）
- 标准版密码管理器只能保存 1 条密码，因此 `data` 通常只对应 1 个条目。

## 2. 数据格式

```
"1" + <8 位小写十六进制校验值> + <十六进制密文>
```

- 第 0 个字符：格式版本号，目前固定为 `'1'`。
- 第 1~8 个字符：`CRC32` 的十六进制（小写），输入见下。
- 第 9 个字符起：偶数长度十六进制，解码后为 Blowfish-ECB 密文（长度应为 8 的倍数）。

实测本机数据长度为 73 个字符 = `1 + 8 + 64` 位十六进制（32 字节密文）。

### 2.1 密钥材料（同时用于 CRC 与加密）

```
keyMaterial = masterPassword 非空 ? UTF8(masterPassword)
                                  : UTF8("the truth is over there")
```

- 固定短语 `the truth is over there`（23 个 ASCII 字符，位于 `.rdata` VA `0x140482220`）**不是前缀**，而是「未设置主密码 / 主密码为空」时的退化默认密钥。
- 函数 `0x14005d590` 负责构造 `keyMaterial` 的 std::string：先把默认短语写入字符串，再检查主密码宽字符串是否为非空；非空时把主密码转为 UTF-8 后**覆盖赋值**（`0x14001ef80` 是 assign/replace 语义，不是 append），因此主密码非空时固定短语不参与 CRC 与加密。
- 主密码为空时跳过转换，字符串保持为默认短语。
- 实测验证：本机主密码（32 个 ASCII 字符）对应的 `CRC32(UTF8(masterPassword))` 与注册表校验值 `0x5643425d` 完全一致；`CRC32(UTF8("the truth is over there" + masterPassword))` 则不匹配。

### 2.2 校验值

```
checksum = CRC32_IEEE(UTF8(keyMaterial))   // 多项式 0xEDB88320，init 0xFFFFFFFF，结果取反
```

- 实现位于 `0x140145d10`，使用的查表数据（VA `0x1404A3360`）与标准 CRC32 表一致。
- 主密码非空时校验值就是 `CRC32(UTF8(masterPassword))`，不包含固定短语，也不校验密文本身。
- 主密码输错时 CRC 不匹配，读取函数返回错误（界面提示数据损坏/校验失败）。

### 2.3 密文

- 算法：**Blowfish-ECB**，标准 P 表 / S 盒（π 常数），密钥直接使用上述 `keyMaterial`（不做 KDF 拉伸）。
- 密钥扩展：`0x14014a4b0`（标准 Blowfish 初始化后与 keyMaterial 循环异或展开）。
- 解密：`0x14014ae50`，按 8 字节分组独立解密（ECB，无 IV、无链接）。
- 填充方式尚未实测（从解析路径看解密后按 C 字符串处理，疑似零填充或 PKCS#5；如要自行解密，可先按去尾部 0x00 验证）。
- 解密后的明文是文本条目：`\n` 分行、`\t` 分字段（解析函数 `0x14005d030` 中对 `\n` 与 `\t` 的处理可见）。

### 2.4 读取 / 保存流程（静态分析）

- 读取主流程 `0x14005c410`：
  1. 用主密码构造 `keyMaterial`（调用 `0x14005d590`）。
  2. 调用 `0x14005c210` 读注册表 `data`（`RegQueryValueExW`，接受类型 1/2/7）。
  3. 取 `Left(1)` 校验版本号 `'1'`；`Mid(1,8)` 解析为 32 位校验值。
  4. 对 `keyMaterial` 做 CRC32（`0x140145d10`）并与校验值比较。
  5. `Mid(9, len-9)` 逐两字符解析十六进制为字节。
  6. 用 `keyMaterial` 做 Blowfish 解密（`0x14014ae50`），再按 `\n` / `\t` 解析成条目。
- 保存/写入：`0x14005c880` 一系（序列化 → Blowfish 加密 → hex → 拼上 `1` + CRC32 → `0x14005cc20` 写回注册表）。
- 写入/读取用的注册表路径由全局 std::wstring 缓存（`Software\Bandizip\passman`，在启动时初始化）。

## 3. 对话框与控件（用于 UI 自动化）

- 主密码输入对话框模板：`IDD_PASSMAN_ENTERMASTPASS`（MFC 标准 `#32770` 对话框，属于 `Bandizip.exe` 进程）。
- 相关类（RTTI）：`CPassManDlg`、`CPassManMasterPassInput`、`CPassManEditDlg`。
- 主密码输入框控件 ID：**`0x5ba`**（函数 `0x140099dae` 附近：`GetDlgItemText(hDlg, 0x5ba, ...)`，随后把文本写入应用单例 `[app + 0x170]`）。
- 确认按钮为标准 `IDOK (1)`；UI 自动化里可优先按 `IDOK` 找，退化时枚举 `Button` 文本「确定」/「OK」。
- 应用单例基址 `0x14053F4E0`（`0x14002c8e0` 返回），其 `+0x170` 字段存放当前会话的主密码（std::wstring）；清空该字段即表示无主密码。仅作为理解，不读取该内存。

## 4. 安全评估

比官方帮助页所述「存注册表且不加密」要好——该版本确实做了加密，但设计偏弱：

- 主密码直接转 UTF-8 作为密钥（不拼接固定短语），无慢哈希 / KDF 拉伸；
- 校验值是 `CRC32(UTF8(主密码))`（32 位，可离线快速验证猜测），本质上是主密码的校验码；
- Blowfish-ECB、无 IV、无认证（MAC/AEAD），密文被篡改不会被校验发现；
- 未设置主密码时密钥退化为公开常量 `the truth is over there`，任何人都能解密（与官方「没设主密码谁都能看」一致）；
- 解锁后主密码明文常驻 Bandizip 进程内存（`[app+0x170]`）。

## 5. 对 BandizipPlus 的用途

- **首次配置校验**：对用户输入的主密码计算 `CRC32(UTF8(主密码))`，与 `data` 第 1~8 位比较；不一致直接提示输错，避免保存错误密码。
- **自动填充**：`SetWinEventHook` 监听窗口事件 → 匹配 `#32770` + `Bandizip.exe` + 控件 `0x5ba` → Windows Hello 解锁出主密码 → `WM_SETTEXT` 填入 `0x5ba` → `BM_CLICK` 点击 `IDOK`。
- 若 Bandizip 升级改变数据格式或对话框结构，`version != '1'` / 找不到控件会安全失败（不填、不破坏数据），需要重新适配。