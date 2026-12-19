# Dungreed True Co-op

方案一的实验性开发分支：使用真正的第二个 `Player` 实例，而不是原版只有单武器、
单技能的辅助 `Player_2P`。

## 当前版本（0.5.0）

- 主界面右上角可切换“本地双人分屏”。
- 实例化第二个真正的 `Player`，每个玩家拥有原版 `Player.inventory`、
  双主武器槽、双副武器槽及饰品槽数据结构。
- 第二位玩家使用 Rewired Player 1，即连接到电脑的蓝牙/XInput 手柄。
- 主玩家使用原版 Rewired Player 0。
- 左右分屏：原主相机裁切到左半屏，并为玩家 2 创建独立跟随相机。
- 分屏保留原 `MainCamera` 全幅内部渲染，只裁切最终的 `PixelCameraRenderer`
  输出子相机；这修复了把 RenderTexture 根相机裁半后产生的中央黑色带。
- 为玩家 2 显示独立的生命和金币 HUD。
- 玩家 2 有独立金币字段与基础武器实例；当前仍属于实验版本。
- 地牢入口需要两位玩家都进入触发区后才会启动进入流程。
- 下一层大门需要两位玩家都在门前；主玩家按 `F`，玩家 2 按手柄
  Button 6（通常对应 Back / View / Select），两次输入在 1.5 秒内完成后开门。
- 单个玩家生命归零时进入倒地状态：不可移动、攻击或交互，并暂时无敌。
- 队友保持靠近时，主玩家按住 `E`，或玩家 2 按住手柄 Button 7
  （通常对应 Start / Menu），持续 5 秒可救起以 50% 生命起身。
- 两位玩家同时倒地才会调用原版失败结算。
- 玩家 2 拥有独立的能力树等级、英雄等级、经验和剩余能力点数据。
- 玩家 2 的金币、生命比例、15 格背包、两套主副武器及最多 12 个饰品槽
  会写入当前存档的独立 `TrueCoop2P_` 字段并在下次启动时恢复。
- 玩家 2 可打开原版背包界面；界面打开时游戏会临时把 `currentPlayer`
  切换为玩家 2，关闭后恢复主玩家。
- 任一玩家打开背包后按 `K`，或玩家 2 按手柄 Button 4，可打开“背包物品转移”。
  界面列出背包物品、已装备主副武器和饰品，选择后直接交给另一位玩家并重新装备。
- 33 个 `NPC_*`、`DungeonNPC_*`、`TownNPC_*` 交互入口会依据实际交互角色切换
  `currentPlayer`，因此训练、技能重置、铁匠、枪匠和其他使用当前玩家的 NPC
  会操作玩家 2 自己的金币、能力树、背包和装备。
- 玩家 2 打开任何原生界面时，其手柄会临时交给 Rewired Player 0 供原生 UGUI
  导航、确认和取消；界面完全关闭后再还回 Rewired Player 1。
- 普通商店分别维护主玩家与玩家 2 的 `ShopItemInfo[]`，购买和重掷互不消耗对方库存。
- 食品店生成后立即将食品数量翻倍，并为两个玩家分别维护 `MyFood[]` 售出状态。
- 两套商店库存及售出状态分别写入 `TrueCoop2P_Shop_*` / `TrueCoop2P_Food_*` 存档字段，
  原版主玩家对象数据在玩家 2 交互后恢复。
- 铁匠、枪匠和铁砧师的使用标记按玩家保存，主玩家领取后不会阻止玩家 2 领取。
- 原生限时试炼的 `TaskObject` / `TaskObject_Mini`、完成物、结束奖励柜及
  `TaskCleared` 结果按玩家分别保存；玩家 2 的交互上下文会保持到试炼角色重置后。

## 仍需人工验收

- 实体蓝牙/XInput 手柄在具体品牌驱动下的映射。
- 真实地牢房间门前的手动 F + Button 6 操作，以及跨多层长流程存档兼容。
- 高刷新率、超宽屏和不同分辨率下的相机/Post-processing 视觉检查。

## 构建

```powershell
dotnet build .\DungreedTrueCoop.csproj -c Release `
  -p:DungreedDir="D:\steam\steamapps\common\Dungreed" `
  -p:BepInExCoreDir="D:\steam\steamapps\common\Dungreed\BepInEx\core"
```

## 已执行的端到端验证

使用 ViGEmBus + `tools/virtual_gamepad_e2e.py` 创建虚拟 Xbox 手柄，并在游戏的
临时副本中验证：

- Rewired Player 1 实际驱动玩家 2 移动。
- Start / Menu 打开玩家 2 的原生背包。
- 方向键和确认/取消键操作原生 UGUI 菜单。
- LB 打开转移界面，界面读取玩家 2 自己的主武器。
- 鼠标点击条目后日志确认短剑从玩家 2 转移到主玩家。
- 主玩家倒地的测试状态由玩家 2 按住 Start / Menu 救援，5 秒后成功起身。
- 重启后日志确认 `TrueCoop2P_` 金币、背包、装备与能力点数据恢复成功。
- 每次测试均检查 BepInEx 日志，结果为 0 Error / Exception。

测试钩子只有在命令行模式传入 `--coop-e2e-autostart`、
`--coop-e2e-down-main` 时才生效；正常游戏启动不会自动读档或注入倒地。

