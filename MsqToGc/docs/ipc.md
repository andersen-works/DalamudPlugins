# IPC一覧（インストール版のソースから抽出）

Lifestreamのみ、インストール版のコミット(5a10d2a0)が公開リポジトリになく、タグ2.6.1.5(d478087)で代用。IPCメソッド名63件がインストール済みDLLに存在することは確認済み（引数の型は未照合）。

## Questionable 15.756.3.64
`Questionable/External/QuestionableIpc.cs`、`Controller/QuestRegistry.cs`、`CombatModules/WrathComboModule.cs`

| 名前 | 引数 | 戻り値 |
|---|---|---|
| `Questionable.IsRunning` | — | `bool` |
| `Questionable.GetCurrentQuestId` | — | `string?` |
| `Questionable.GetCurrentStepData` | — | `StepData? {string QuestId; byte Sequence; int Step; string InteractionType; Vector3? Position; uint TerritoryId}` |
| `Questionable.GetCurrentlyActiveEventQuests` | — | `List<string>` |
| `Questionable.StartQuest` | `string questId` | `bool` |
| `Questionable.StartSingleQuest` | `string questId` | `bool` |
| `Questionable.Stop` | `string label` | `bool` |
| `Questionable.IsQuestLocked` | `string questId` | `bool` |
| `Questionable.IsQuestLockedReason` | `string questId` | `(bool, string)` |
| `Questionable.IsQuestComplete` | `string questId` | `bool` |
| `Questionable.IsReadyToAcceptQuest` | `string questId` | `bool` |
| `Questionable.IsQuestAccepted` | `string questId` | `bool` |
| `Questionable.IsQuestUnobtainable` | `string questId` | `bool` |
| `Questionable.ImportQuestPriority` | `string encoded` | `bool` |
| `Questionable.ClearQuestPriority` | — | `bool` |
| `Questionable.AddQuestPriority` | `string questId` | `bool` |
| `Questionable.InsertQuestPriority` | `int index, string questId` | `bool` |
| `Questionable.ExportQuestPriority` | — | `string` |
| `Questionable.StartGathering` | `uint npcId, uint itemId, byte classJob, int quantity` | `bool` |
| `Questionable.StartGatheringComplex` | `uint npcId, uint itemId, byte classJob, int quantity, ushort collectability` | `bool` |
| `Questionable.RedoLookup` | `uint questId` | `string` |
| `Questionable.RedoLookupIndex` | `uint questId` | `Tuple<string,int>` |
| `Questionable.ReloadData（イベント）` | — | `object (SendMessage)` |

このほか `<CallbackPrefix>.WrathComboCallback`（`int, string` のAction。Wrath Combo用のコールバック）。

## vnavmesh 1.2.3.15
`vnavmesh/IPCProvider.cs`。`Task<…>` や経路型は元の実装の戻り値

| 名前 | 引数 | 戻り値 |
|---|---|---|
| `vnavmesh.Nav.IsReady` | — | `bool` |
| `vnavmesh.Nav.BuildProgress` | — | `float` |
| `vnavmesh.Nav.Reload` | — | `bool` |
| `vnavmesh.Nav.Rebuild` | — | `bool` |
| `vnavmesh.Nav.Pathfind` | `Vector3 from, Vector3 to, bool fly` | `Task<List<Vector3>>` |
| `vnavmesh.Nav.PathfindWithTolerance` | `Vector3 from, Vector3 to, bool fly, float range` | `Task<List<Vector3>>` |
| `vnavmesh.Nav.PathfindAvoid` | `Vector3 from, Vector3 to, bool fly, Vector3 avoidCenter, float avoidRadius` | `Task<List<Vector3>>` |
| `vnavmesh.Nav.PathfindCancelable` | `Vector3 from, Vector3 to, bool fly, CancellationToken` | `Task<List<Vector3>>` |
| `vnavmesh.Nav.PathfindCancelAll` | — | `Action` |
| `vnavmesh.Nav.PathfindInProgress` | — | `bool` |
| `vnavmesh.Nav.PathfindNumQueued` | — | `int` |
| `vnavmesh.Nav.IsAutoLoad` | — | `bool` |
| `vnavmesh.Nav.SetAutoLoad` | `bool` | `Action（設定を保存する）` |
| `vnavmesh.Nav.BuildBitmap` | `Vector3 start, string filename, float pixelSize` | `BuildBitmapの戻り値` |
| `vnavmesh.Nav.BuildBitmapBounded` | `Vector3, string, float, Vector3 min, Vector3 max` | `同上` |
| `vnavmesh.Nav.BuildBitmapMulti` | `List<Vector3>, string, float` | `同上` |
| `vnavmesh.Nav.BuildBitmapMultiBounded` | `List<Vector3>, string, float, Vector3 min, Vector3 max` | `同上` |
| `vnavmesh.Query.Mesh.NearestPoint` | `Vector3, float halfExtentXZ, float halfExtentY` | `Vector3?` |
| `vnavmesh.Query.Mesh.IsPointOnMesh` | `Vector3, float halfExtentY, bool allowUnreachable` | `bool` |
| `vnavmesh.Query.Mesh.NearestPointReachable` | `Vector3, float, float` | `Vector3?` |
| `vnavmesh.Query.Mesh.PointOnFloor` | `Vector3, bool allowUnlandable, float halfExtentXZ` | `Vector3?` |
| `vnavmesh.Query.Mesh.FlagToPoint` | — | `Vector3?` |
| `vnavmesh.Path.MoveTo` | `List<Vector3>, bool fly` | `Action` |
| `vnavmesh.Path.Stop` | — | `Action` |
| `vnavmesh.Path.IsRunning` | — | `bool` |
| `vnavmesh.Path.NumWaypoints` | — | `int` |
| `vnavmesh.Path.ListWaypoints` | — | `List<Vector3>` |
| `vnavmesh.Path.GetMovementAllowed` | — | `bool` |
| `vnavmesh.Path.SetMovementAllowed` | `bool` | `Action` |
| `vnavmesh.Path.GetAlignCamera` | — | `bool` |
| `vnavmesh.Path.SetAlignCamera` | `bool` | `Action` |
| `vnavmesh.Path.GetTolerance` | — | `float` |
| `vnavmesh.Path.SetTolerance` | `float` | `Action` |
| `vnavmesh.SimpleMove.PathfindAndMoveTo` | `Vector3 dest, bool fly` | `bool` |
| `vnavmesh.SimpleMove.PathfindAndMoveCloseTo` | `Vector3 dest, bool fly, float range` | `bool` |
| `vnavmesh.SimpleMove.PathfindInProgress` | — | `bool` |
| `vnavmesh.Window.IsOpen` | — | `bool` |
| `vnavmesh.Window.SetOpen` | `bool` | `Action` |
| `vnavmesh.DTR.IsShown` | — | `bool` |
| `vnavmesh.DTR.SetShown` | `bool` | `Action` |

## Lifestream 2.6.1.5
`refs/Lifestream/Lifestream/IPC/IPCProvider.cs`（EzIPC。名前は `Lifestream.メソッド名`。void は Action）

| 名前 | 引数 | 戻り値 |
|---|---|---|
| `Lifestream.Instance` | — | `IDalamudPlugin` |
| `Lifestream.ExecuteCommand` | `string arguments` | `void` |
| `Lifestream.BuildAddressBookEntry` | `string worldStr, string cityStr, string wardNum, string plotApartmentNum, bool isApartment, bool isSubdivision` | `AddressBookEntryTuple` |
| `Lifestream.IsHere` | `AddressBookEntryTuple addressBookEntryTuple` | `bool` |
| `Lifestream.IsQuickTravelAvailable` | `AddressBookEntryTuple addressBookEntryTuple` | `bool` |
| `Lifestream.GoToHousingAddress` | `AddressBookEntryTuple addressBookEntryTuple` | `void` |
| `Lifestream.IsBusy` | — | `bool` |
| `Lifestream.Abort` | — | `void` |
| `Lifestream.CanVisitSameDC` | `string world` | `bool` |
| `Lifestream.CanVisitCrossDC` | `string world` | `bool` |
| `Lifestream.TPAndChangeWorld` | `string w, bool isDcTransfer, string secondaryTeleport, bool noSecondaryTeleport, int? gateway, bool? doNotify, bool? returnToGateway` | `void` |
| `Lifestream.GetWorldChangeAetheryteByTerritoryType` | `uint territoryType` | `int?` |
| `Lifestream.ChangeWorld` | `string world` | `bool` |
| `Lifestream.ChangeWorldById` | `uint worldId` | `bool` |
| `Lifestream.AethernetTeleport` | `string destination` | `bool` |
| `Lifestream.AethernetTeleportByPlaceNameId` | `uint placeNameRowId` | `bool` |
| `Lifestream.AethernetTeleportById` | `uint aethernetSheetRowId` | `bool` |
| `Lifestream.HousingAethernetTeleportById` | `uint housingAethernetSheetRow` | `bool` |
| `Lifestream.AethernetTeleportToFirmament` | — | `bool` |
| `Lifestream.GetActiveAetheryte` | — | `uint` |
| `Lifestream.GetActiveCustomAetheryte` | — | `uint` |
| `Lifestream.GetActiveResidentialAetheryte` | — | `uint` |
| `Lifestream.Teleport` | `uint destination, byte subIndex` | `bool` |
| `Lifestream.TeleportToFC` | — | `bool` |
| `Lifestream.TeleportToHome` | — | `bool` |
| `Lifestream.TeleportToApartment` | — | `bool` |
| `Lifestream.GetHousePathData` | `ulong CID` | `(HousePathData Private, HousePathData FC)` |
| `Lifestream.GetSharedHousePathData` | — | `HousePathData` |
| `Lifestream.GetResidentialTerritory` | `ResidentialAetheryteKind r` | `uint` |
| `Lifestream.GetPlotEntrance` | `uint territory, int plot` | `Vector3?` |
| `Lifestream.EnqueuePropertyShortcut` | `TaskPropertyShortcut.PropertyType type, HouseEnterMode? mode` | `void` |
| `Lifestream.EnterApartment` | `bool enter` | `void` |
| `Lifestream.EnqueueInnShortcut` | `int? innIndex` | `void` |
| `Lifestream.EnqueueLocalInnShortcut` | `int? innIndex` | `void` |
| `Lifestream.GetCurrentPlotInfo` | — | `(ResidentialAetheryteKind Kind, int Ward, int Plot)?` |
| `Lifestream.CanChangeInstance` | — | `bool` |
| `Lifestream.GetNumberOfInstances` | — | `int` |
| `Lifestream.ChangeInstance` | `int number` | `void` |
| `Lifestream.GetCurrentInstance` | — | `int` |
| `Lifestream.HasApartment` | — | `bool?` |
| `Lifestream.HasPrivateHouse` | — | `bool?` |
| `Lifestream.HasSharedEstate` | — | `bool?` |
| `Lifestream.HasFreeCompanyHouse` | — | `bool?` |
| `Lifestream.Move` | `List<Vector3> path` | `void` |
| `Lifestream.MoveEx` | `List<Vector3> path, bool? ignoreDeltaY, float? destTolerance, float? tolerance` | `void` |
| `Lifestream.CanMoveToWorkshop` | — | `bool` |
| `Lifestream.MoveToWorkshop` | — | `void` |
| `Lifestream.GetRealTerritoryType` | — | `uint` |
| `Lifestream.CanAutoLogin` | — | `bool` |
| `Lifestream.ConnectAndOpenCharaSelect` | `string charaName, string charaHomeWorld` | `bool` |
| `Lifestream.InitiateTravelFromCharaSelectScreen` | `string charaName, string charaHomeWorld, string destination, bool noLogin` | `bool` |
| `Lifestream.CanInitiateTravelFromCharaSelectList` | — | `bool` |
| `Lifestream.ConnectAndTravel` | `string charaName, string charaHomeWorld, string destination, bool noLogin` | `bool` |
| `Lifestream.InitiateLoginFromCharaSelectScreen` | `string charaName, string charaHomeWorld` | `bool` |
| `Lifestream.ConnectAndLogin` | `string charaName, string charaHomeWorld` | `bool` |
| `Lifestream.EnqueueCustomAlias` | `CustomAlias alias, bool force, int? inclusiveStart, int? inclusiveEnd` | `void` |
| `Lifestream.EnqueueCustomAliasFromString` | `string aliasString, bool force, int? inclusiveStart, int? inclusiveEnd` | `void` |
| `Lifestream.ChangeCharacter` | `string name, string world` | `ErrorCode` |
| `Lifestream.ChangeCharacterAndTravel` | `string name, string world, string destinationWorld` | `ErrorCode` |
| `Lifestream.Logout` | — | `ErrorCode` |
| `Lifestream.GetAddressBookEntries` | — | `List<AddressBookEntryTuple>` |
| `Lifestream.FindCustomAliasByCommand` | `string command` | `CustomAlias` |
| `Lifestream.GetAddressBookEntriesWithFolders` | — | `Dictionary<string, List<AddressBookEntryTuple>>` |
| `Lifestream.OnHouseEnterError`（イベント） | — | `System.Action` |

## TextAdvance 3.3.0.1
`refs/TextAdvance/TextAdvance/Services/IPCProvider.cs`（EzIPC。名前は `TextAdvance.メソッド名`。void は Action）

| 名前 | 引数 | 戻り値 |
|---|---|---|
| `TextAdvance.EnableExternalControl` | `string requester, ExternalTerritoryConfig config` | `bool` |
| `TextAdvance.DisableExternalControl` | `string requester` | `bool` |
| `TextAdvance.IsInExternalControl` | — | `bool` |
| `TextAdvance.IsEnabled` | — | `bool` |
| `TextAdvance.GetEnableQuestAccept` | — | `bool` |
| `TextAdvance.GetEnableQuestComplete` | — | `bool` |
| `TextAdvance.GetEnableRewardPick` | — | `bool` |
| `TextAdvance.GetEnableCutsceneEsc` | — | `bool` |
| `TextAdvance.GetEnableCutsceneSkipConfirm` | — | `bool` |
| `TextAdvance.GetEnableRequestHandin` | — | `bool` |
| `TextAdvance.GetEnableRequestFill` | — | `bool` |
| `TextAdvance.GetEnableTalkSkip` | — | `bool` |
| `TextAdvance.GetEnableAutoInteract` | — | `bool` |
| `TextAdvance.IsPaused` | — | `bool` |
| `TextAdvance.EnqueueMoveAndInteract` | `MoveData data` | `void` |
| `TextAdvance.EnqueueMoveTo2DPoint` | `MoveData data, float distance` | `void` |
| `TextAdvance.EnqueueMoveTo3DPoint` | `MoveData data, float distance` | `void` |
| `TextAdvance.Stop` | — | `void` |
| `TextAdvance.IsBusy` | — | `bool` |

## Boss Mod 7.5.8.19
`BossMod/Services/IpcService.cs`（すべてFunc）

| 名前 | 引数 | 戻り値 |
|---|---|---|
| `BossMod.HasModuleByDataId` | `uint dataId` | `bool` |
| `BossMod.Configuration` | `IReadOnlyList<string> args, bool save` | `ConsoleCommandの戻り値` |
| `BossMod.Configuration.LastModified` | — | `DateTime` |
| `BossMod.Configuration.DisableModule` | `string name, bool disable` | `bool` |
| `BossMod.Rotation.ActionQueue.HasEntries` | — | `bool` |
| `BossMod.Rotation.GetActiveModules` | — | `List<string>` |
| `BossMod.Rotation.IsAutorotationActive` | — | `bool` |
| `BossMod.Rotation.IsAutoTargetActive` | — | `bool` |
| `BossMod.Rotation.ActionTweaks.IsManualQueueEnabled` | — | `bool` |
| `BossMod.Rotation.ActionTweaks.IsSmartTargetingEnabled` | — | `bool` |
| `BossMod.Rotation.ActionTweaks.IsPreventMovingWhileCastingEnabled` | — | `bool` |
| `BossMod.Rotation.ActionTweaks.IsMoveEscapeHatchHeld` | — | `bool` |
| `BossMod.AI.IsEnabled` | — | `bool` |
| `BossMod.AI.IsAutoTargetEnabled` | — | `bool` |
| `BossMod.Presets.ListAll` | — | `List<string>` |
| `BossMod.Presets.Get` | `string name` | `string?` |
| `BossMod.Presets.Create` | `string serialized, bool overwrite` | `bool` |
| `BossMod.Presets.Delete` | `string name` | `bool` |
| `BossMod.Presets.GetActive` | — | `string?` |
| `BossMod.Presets.SetActive` | `string name` | `bool` |
| `BossMod.Presets.ClearActive` | — | `bool` |
| `BossMod.Presets.GetForceDisabled` | — | `bool` |
| `BossMod.Presets.SetForceDisabled` | — | `bool` |
| `BossMod.Presets.Activate` | `string name` | `bool` |
| `BossMod.Presets.Deactivate` | `string name` | `bool` |
| `BossMod.Presets.GetActiveList` | — | `List<string>` |
| `BossMod.Presets.SetActiveList` | `List<string> names` | `bool` |
| `BossMod.Presets.AddTransientStrategy` | `string preset, string module, string track, string value` | `bool` |
| `BossMod.Presets.AddTransientStrategyTargetEnemyOID` | `string preset, string module, string track, string value, int oid` | `bool` |
| `BossMod.Presets.ClearTransientStrategy` | `string preset, string module, string track` | `bool` |
| `BossMod.Presets.ClearTransientModuleStrategies` | `string preset, string module` | `bool` |
| `BossMod.Presets.ClearTransientPresetStrategies` | `string preset` | `bool` |
| `BossMod.ObstacleMap.Generate` | `Vector3 center, float radius, bool writeToFile` | `bool` |
| `BossMod.ObstacleMap.GetGenerationStatus` | — | `TaskStatus` |
| `BossMod.ObstacleMap.HasTempMap` | — | `bool` |
| `BossMod.ObstacleMap.ClearTempMap` | — | `bool` |
| `BossMod.ObstacleMap.EvaluateTempMapQuality` | — | `BitmapQuality?` |

## AutoDuty 0.0.0.403
`refs/AutoDuty/AutoDuty/IPC/IPCProvider.cs`（EzIPC。名前は `AutoDuty.メソッド名`。void は Action）

| 名前 | 引数 | 戻り値 |
|---|---|---|
| `AutoDuty.ListConfig` | — | `void` |
| `AutoDuty.GetConfig` | `string config` | `string` |
| `AutoDuty.SetConfig` | `string config, object setting` | `void` |
| `AutoDuty.PushConfigOverrides` | `object overrides` | `bool` |
| `AutoDuty.PopConfigOverrides` | — | `bool` |
| `AutoDuty.Run` | `uint   territoryType, int loops = 0, bool bareMode = false` | `void` |
| `AutoDuty.Start` | `bool startFromZero = true` | `void` |
| `AutoDuty.Stop` | — | `void` |
| `AutoDuty.IsNavigating` | — | `bool` |
| `AutoDuty.IsLooping` | — | `bool` |
| `AutoDuty.IsStopped` | — | `bool` |
| `AutoDuty.ContentHasPath` | `uint territoryType` | `bool` |
| `AutoDuty.SetLevelingMode` | `int mode` | `void` |
| `AutoDuty.PluginConfig` | `string name, bool enable` | `void` |
| `AutoDuty.RunForPlugin` | `string pluginName, uint territoryType, int loops = 0, bool bareMode = false` | `void` |
| `AutoDuty.WrathComboCallback` | `int reason, string s` | `void` |

## Quest Map 15.755.2.0
`QuestMap/Ipc.cs`（UIを開くだけ）

| 名前 | 引数 | 戻り値 |
|---|---|---|
| `QuestMap.ShowGraphByQuestId` | `uint questId` | `bool` |
| `QuestMap.ShowInfoByQuestId` | `uint questId` | `bool` |
