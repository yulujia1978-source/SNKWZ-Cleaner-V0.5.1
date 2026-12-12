namespace Cleaner;

static class Words
{
    public static string Language = "zh";

    static readonly Dictionary<string, string[]> Strings = """
Overview|首页概览|概要
Show files in this folder|只看此文件夹|このフォルダー内のファイルを表示
Clear folder filter|取消文件夹筛选|フォルダー絞り込みを解除
File attributes|文件属性|ファイル属性
Verified safe files|安全垃圾|検証済みの不要ファイル
Manual cleanup|手动清理|手動クリーンアップ
High risk|高风险|高リスク
Windows protection|系统保护|Windows 保護
Windows safety unverified|无法排除系统风险|システムへの影響が未確認
Identity unavailable|无法验证文件身份|ファイル識別情報を確認できません
User protected|用户设定保护|ユーザーによる保護
Protected link|链接受保护|リンク保護
Protected attributes|文件属性限制|ファイル属性による制限
File in use|文件正在使用|ファイルは使用中です
View app files|查看软件全部文件|アプリの全ファイルを表示
Permanently delete selected files|永久删除所选文件|選択したファイルを完全に削除
Recycled file size|已移入回收站的文件大小|ごみ箱に移動したファイルのサイズ
Confirm high-risk deletion|再次确认高风险删除|高リスクな削除の再確認
Recycle selected files. This keeps the space in use until the Recycle Bin is emptied.|选中的文件将移入回收站。清空回收站后才释放这些空间。|選択したファイルをごみ箱に移動します。ごみ箱を空にするまで容量は解放されません。
Selected files will be permanently deleted and cannot be restored from the Recycle Bin.|所选文件将永久删除，无法从回收站恢复。|選択したファイルは完全に削除され、ごみ箱から復元できません。
Deleting these files can damage an app or project, remove chats or settings, or require you to sign in again.|删除可能导致软件或工程无法正常打开、聊天记录及设置丢失，或需要重新登录。建议优先使用软件自带的管理或卸载功能。|削除すると、アプリやプロジェクトが開けなくなったり、履歴や設定が失われたり、再ログインが必要になったりします。アプリ内の管理機能やアンインストールを優先してください。
Select individual high-risk files. Close the associated app before deleting.|高风险文件需逐项勾选。删除前请正常关闭相关软件。|高リスクのファイルは個別に選択し、削除前に関連アプリを終了してください。
Windows components are locked. Chats and projects require a separate risk confirmation.|Windows 关键组件强制保护。聊天记录和工程需要单独确认风险。|Windows の重要コンポーネントは保護されます。チャット履歴とプロジェクトには別途確認が必要です。
Windows Storage Sense|Windows 存储感知|Windows ストレージ センサー
Windows Delivery Optimization|Windows 传递优化|Windows 配信の最適化
User Temp nested temporary files|用户 Temp 子目录临时文件|ユーザー Temp の下位フォルダーの一時ファイル
Windows Temp nested temporary files|Windows Temp 子目录临时文件|Windows Temp の下位フォルダーの一時ファイル
Windows Temp archived setup logs|Windows Temp 旧安装日志|Windows Temp の古いセットアップ ログ
Windows Temp WER dumps|Windows Temp 错误报告转储|Windows Temp のエラー報告ダンプ
AMD Radeon diagnostics|AMD Radeon 旧诊断日志|AMD Radeon の古い診断ログ
Find system and app caches, temporary files, and logs to free disk space.|查找系统与软件产生的缓存、临时文件和日志，释放磁盘空间。|システムやアプリのキャッシュ、一時ファイル、ログを調べて空き容量を確保します。
C: drive usage|C 盘使用情况|C: の使用状況
General app caches|软件缓存（通用）|アプリキャッシュ（一般）
App caches|软件缓存|アプリキャッシュ
Temporary files, thumbnails, and error reports|临时文件、缩略图缓存和错误报告|一時ファイル、サムネイル、エラーレポート
Browser and application temporary data|浏览器与软件产生的临时数据|ブラウザーやアプリの一時データ
Reviewed WeChat caches and logs|已审查的微信缓存与日志|確認済みの WeChat キャッシュとログ
Reviewed QQ caches and logs|已审查的 QQ 缓存与日志|確認済みの QQ キャッシュとログ
Reviewed Jianying caches and logs|已审查的剪映缓存与日志|確認済みの Jianying キャッシュとログ
Reviewed CapCut caches and logs|已审查的 CapCut 缓存与日志|確認済みの CapCut キャッシュとログ
Review personal files individually|个人文件，需逐项确认|個人ファイルは個別に確認
More|更多|その他
{0:N0} items selected|已选择 {0:N0} 个清理项目|{0:N0} 件選択済み
{0:N0} cleanup candidates found|共发现 {0:N0} 个清理候选|クリーンアップ候補 {0:N0} 件
Scan scope|扫描范围|スキャン範囲
Scan duration|扫描耗时|スキャン所要時間
Refresh duration|刷新耗时|更新所要時間
Total cleanup candidates|候选文件总量|クリーンアップ候補の容量
Candidates and media|候选与个人文件|候補と個人ファイル
Cleanup space distribution|清理空间分布|項目別の容量
Cleanup item|清理项目|クリーンアップ項目
Space used|占用空间|使用容量
Cleanup level|清理等级|クリーンアップ区分
Suggested action|建议处理|推奨操作
Recommended|建议清理|削除を推奨
Manually select|手动选择|手動選択
Cleanup notes|清理说明|クリーンアップの説明
Cleanup advice|清理建议|クリーンアップのガイド
Safe cleanup|安全清理|安全なクリーンアップ
A · Safe|A级 安全|A · 安全
B · Deep|B级 深度|B · 詳細
Personal files|个人文件|個人ファイル
Read only|只读|閲覧専用
Important|重要提示|重要
Only verified temporary data is selected for quick cleanup.|快捷清理的默认选择为已审查的临时数据。|簡単クリーンアップでは確認済みの一時データを選択します。
Photos and videos require individual selection.|照片和视频需逐项选择。|写真と動画は個別に選択します。
Windows components, chat records, and projects are protected.|系统关键文件、聊天记录和工程文件受保护。|システムの重要ファイル、チャット履歴、プロジェクトは保護されます。
Expand details|展开详情|詳細を展開
Collapse details|收起详情|詳細を閉じる
All items|全部项目|すべての項目
Back to home|返回首页|ホームに戻る
Only personal files can be moved to the Recycle Bin. Other results are read-only.|仅可将个人文件移入回收站，用途不明的文件只供查看。|ごみ箱に移動できるのは個人ファイルです。その他の項目は閲覧専用です。
Close report|关闭|閉じる
Files that could not be processed|未能处理的文件|処理できなかったファイル
Deep clean|深度清理|詳細クリーンアップ
Deep candidates|可选深度清理|任意の詳細クリーンアップ
Vivaldi|Vivaldi 网页缓存|Vivaldi ウェブキャッシュ
Chrome GPU cache|Chrome GPU 缓存|Chrome GPU キャッシュ
Edge GPU cache|Edge GPU 缓存|Edge GPU キャッシュ
Brave GPU cache|Brave GPU 缓存|Brave GPU キャッシュ
Opera GPU cache|Opera GPU 缓存|Opera GPU キャッシュ
Chrome Beta|Chrome Beta 缓存|Chrome Beta キャッシュ
Edge Beta|Edge Beta 缓存|Edge Beta キャッシュ
Discord crash dumps|Discord 崩溃转储|Discord クラッシュダンプ
LINE maintenance logs|LINE 维护日志|LINE メンテナンスログ
Epic launcher logs|Epic 启动器日志|Epic ランチャーログ
EA Desktop logs|EA Desktop 日志|EA Desktop ログ
Battle.net logs|战网日志|Battle.net ログ
Teams classic logs|经典版 Teams 日志|旧版 Teams ログ
Steam web cache|Steam 网页缓存|Steam ウェブキャッシュ
Spotify logs|Spotify 日志|Spotify ログ
Zoom logs|Zoom 日志|Zoom ログ
VLC cache index|VLC 缓存索引|VLC キャッシュインデックス
VLC store review|VLC 商店版临时文件分析|VLC ストア版一時ファイルの分析
PotPlayer logs|PotPlayer 日志|PotPlayer ログ
Lightroom logs|Lightroom 日志|Lightroom ログ
Media Encoder logs|Adobe Media Encoder 日志|Adobe Media Encoder ログ
QQ diagnostics review|QQ 诊断文件分析|QQ 診断ファイルの分析
WeChat diagnostics review|微信诊断文件分析|WeChat 診断ファイルの分析
WeCom diagnostics review|企业微信诊断文件分析|WeCom 診断ファイルの分析
DingTalk diagnostics review|钉钉诊断文件分析|DingTalk 診断ファイルの分析
Claude runtime review|Claude 运行缓存分析|Claude 実行キャッシュの分析
ChatGPT store diagnostics review|ChatGPT 商店版诊断文件分析|ChatGPT ストア版診断ファイルの分析
Windows installer traces|Windows 安装诊断日志|Windows インストール診断ログ
User temporary diagnostics review|用户临时诊断文件分析|ユーザー一時診断ファイルの分析
User WER archive|用户错误报告归档|ユーザーエラーレポートのアーカイブ
Windows archived WER dumps|Windows 已归档错误转储|Windows エラーダンプのアーカイブ
Archived user diagnostic logs|已归档用户诊断日志|アーカイブ済みユーザー診断ログ
Adobe media cache|Adobe 媒体缓存|Adobe メディアキャッシュ
Cursor cache|Cursor 运行缓存|Cursor キャッシュ
Windsurf cache|Windsurf 运行缓存|Windsurf キャッシュ
npm debug logs|npm 过期调试日志|npm 古いデバッグログ
Optional caches may be rebuilt after cleaning.|确认删除后，软件可能重新生成或下载这些缓存。|削除後、アプリがキャッシュを再生成する場合があります。
Files for running apps will be skipped.|仍在运行的软件，其相关文件会跳过。|実行中のアプリに属するファイルはスキップします。
Disabled cleanup rules, one exact name per line|禁用的清理规则，每行填一个完整名称|無効にするルール名 (1行に1件)
Use an exact name from the built-in rule list.|请填写内置规则列表里的完整名称。|内蔵ルール一覧の正確な名前を入力してください。
Windows junk|系统垃圾|Windows の不要ファイル
App junk|软件垃圾|アプリの不要ファイル
App cleanup|软件专项清理|アプリ別クリーンアップ
Windows Disk Cleanup|Windows 磁盘清理|Windows ディスク クリーンアップ
Windows component maintenance|Windows 组件维护|Windows コンポーネントのメンテナンス
Run the Windows task to maintain superseded components?|运行 Windows 自带的旧组件维护任务吗？|Windows のコンポーネント保守タスクを実行しますか？
Empty C: Recycle Bin|清空 C 盘回收站|C: のごみ箱を空にする
No items detected in the C: Recycle Bin.|未检测到 C 盘回收站中的文件。|C: のごみ箱に項目は見つかりませんでした。
Emptying the C: Recycle Bin permanently removes all its items.|清空后，C 盘回收站内的所有项目都会永久删除。|空にすると C: のごみ箱にある項目はすべて完全に削除されます。
File manager|文件管理|ファイル管理
Disk analysis|磁盘分析|ディスク分析
Software space|软件占用|アプリの使用量
WeChat|微信|WeChat
QQ|QQ|QQ
Jianying|剪映|Jianying
CapCut|CapCut|CapCut
App storage locations|软件数据目录|アプリデータの場所
One entry per line: WeChat, QQ, Jianying or CapCut, then = and the folder path.|每行填写软件名和目录，例如 WeChat=D:\\微信数据。支持 WeChat、QQ、Jianying、CapCut。|1行ずつアプリ名=パスを入力 (WeChat、QQ、Jianying、CapCut)。
User-provided location|手动指定的目录|指定した場所
Registry storage location|注册表存储位置|レジストリの保存先
Previous registry location|注册表旧存储位置|レジストリの以前の保存先
Application install location|程序安装目录|インストール先
Observed storage layout|识别到的数据目录结构|検出したデータ構造
Default location|默认目录|既定の場所
Other drive · location only|其他盘 · 仅显示位置|別のドライブ · 場所のみ
C: scan|C 盘扫描范围|C: スキャン範囲
Storage scope|扫描范围|スキャン範囲
App storage categories|软件文件分类|アプリデータの分類
Account folder|账号目录|アカウントフォルダー
View app category files|查看此分类文件|分類内のファイルを表示
Shared software data|无法归属的共享数据|帰属不明の共有データ
Chat records and credentials|聊天记录与账号凭据|チャット記録と資格情報
Chat videos|聊天视频|チャット動画
Chat images|聊天图片|チャット画像
Voice attachments|语音附件|音声添付
Preview images|预览图片|プレビュー画像
Received files|接收的文件|受信ファイル
Application diagnostics|应用诊断文件|アプリの診断ファイル
Unverified application cache|未验证的缓存|未検証のキャッシュ
Update or version files|更新及历史版本文件|更新と以前のバージョン
Editor projects and drafts|剪辑工程与草稿|編集プロジェクトと下書き
Editor exports|导出作品|書き出した作品
Proxy media|代理媒体|プロキシメディア
Render and preview cache|渲染与预览缓存|レンダリングとプレビュー
Audio, subtitle and AI data|音频、字幕与 AI 数据|音声、字幕、AI データ
Downloaded media and effects|下载素材与特效|ダウンロード素材と効果
Editor source or output media|剪辑素材或作品|編集素材または作品
Media and projects|附件与作品|添付と作品
App storage guidance|软件自带清理指引|アプリのストレージ管理
Chat app storage guidance|请在微信或 QQ 的设置中打开存储管理。删除聊天附件后可能无法重新下载。|WeChat または QQ の設定からストレージ管理を開きます。削除した添付を再取得できない場合があります。
Editor app storage guidance|请在剪映或 CapCut 的设置中核对缓存、草稿和导出位置。项目与素材仅供查看。|設定でキャッシュ、下書き、書き出し先を確認します。プロジェクトと素材は閲覧専用です。
Weixin4 diagnostics|微信 4.x 过期诊断日志|WeChat 4.x の古い診断ログ
QQ runtime diagnostics review|QQ 运行数据分析|QQ 実行データの分析
Jianying diagnostics|剪映过期诊断日志|Jianying の古い診断ログ
CapCut diagnostics|CapCut 过期诊断日志|CapCut の古い診断ログ
Jianying unverified cache|剪映缓存分析|Jianying キャッシュの分析
CapCut unverified cache|CapCut 缓存分析|CapCut キャッシュの分析
User setup diagnostic history|用户安装历史日志|ユーザーのセットアップ履歴ログ
Windows rollback diagnostic logs|Windows 安装回滚日志|Windows セットアップのロールバックログ
Allocation differs from disk usage when some data cannot be measured.|已统计的分配空间与磁盘已用空间可能不同。|測定済みの割り当て量とディスクの使用量が異なる場合があります。
Allocated on disk|磁盘分配空间|ディスク割り当て
File size|文件大小|ファイルサイズ
Access denied|拒绝访问|アクセス拒否
Link paths|链接路径|リンクのパス
Hard-link aliases counted once|去重的硬链接路径|集計から除いたハードリンク
Excluded paths|排除路径|除外パス
No allocation reading|缺少分配数据的文件|割り当て情報がないファイル
Volume usage difference|卷已用与已统计的差额|ボリューム使用量との差
Space categories|空间分类|容量の内訳
Folder tree|目录树|フォルダーツリー
User folders|用户目录占用|ユーザーフォルダー
Hidden folders|隐藏路径占用|隠し領域
System reserved files|系统保留文件|システム予約ファイル
Windows system|Windows 系统|Windows システム
Reviewed temporary files|已审查的临时文件|確認済みの一時ファイル
Installed apps|已安装软件|インストール済みアプリ
App data|软件数据|アプリデータ
Development data|开发环境和数据|開発環境とデータ
Game files|游戏文件|ゲームファイル
Unclassified files|未分类文件|未分類のファイル
Program files|程序本体|アプリ本体
Protected data|受保护数据|保護されたデータ
Includes reviewed cache|包含已审查缓存|確認済みキャッシュを含む
Select an app to see its folders|选择软件查看对应目录|アプリを選択してフォルダーを表示
App folder attribution is based on known paths and install records.|软件归属依据已知路径和安装记录。|既知のパスとインストール情報に基づいています。
Version folder; check active version and rollback use|版本目录，待核实当前版本和回滚用途|バージョン用フォルダー。起動中の版と復元用途を要確認
Contains unknown large files|包含用途不明的大文件|用途不明の大きいファイルを含む
App data without a matching install path|未匹配安装路径的软件数据，仅供核查|インストール先を確認できないアプリデータ
Logs older than 60 days|包含超过 60 天的日志|60日以上前のログを含む
Scan folder|扫描指定目录|指定フォルダーをスキャン
Refresh one folder|刷新一个目录|1つのフォルダーを更新
Choose a folder within the last scan.|请选择上次扫描范围内的目录。|前回のスキャン範囲にあるフォルダーを選択してください。
Last folder refresh|最近局部刷新|最後の部分更新
All formats|全部格式|すべての形式
File format|文件格式|ファイル形式
Created|创建时间|作成日時
Attributes|文件属性|属性
Rule source|匹配规则|ルール
View built-in rules|查看内置规则|内蔵ルールを表示
Telegram logs|Telegram 历史日志|Telegram の古いログ
After Effects logs|After Effects 历史日志|After Effects の古いログ
Premiere logs|Premiere 历史日志|Premiere の古いログ
Adobe media cache review|Adobe 媒体缓存分析|Adobe メディアキャッシュの分析
Cursor cache review|Cursor 缓存分析|Cursor キャッシュの分析
Windsurf cache review|Windsurf 缓存分析|Windsurf キャッシュの分析
npm log review|npm 日志分析|npm ログの分析
Failed|失败|失敗
Deleted file size|已删文件逻辑大小|削除ファイルの論理サイズ
App leftovers|软件残留|アプリの残存データ
History|清理记录|履歴
Settings|设置|設定
Scan C:|一键扫描 C:|C: をスキャン
Cancel|取消|キャンセル
Beginner mode|新手模式|初心者モード
Expert mode|高手模式|上級者モード
Clean C: drive|C 盘清理|C: のクリーンアップ
Available on C:|C 盘可用空间|C: の空き容量
Free up C: drive space|给 C 盘腾空间|C: の空き容量を増やす
Confirm cleanup|确认清理|クリーンアップを確認
Review the list before deleting files.|请核对清理清单，确认后才会删除。|削除前にクリーンアップ一覧を確認してください。
Review scan results|扫描完成，等待确认|スキャン完了。内容を確認してください
Scan first, then review and confirm cleanup.|扫描后会先显示清理清单，确认后才会删除。|スキャン後に一覧が表示されます。確認してから削除します。
file count unit|个文件|件のファイル
Looking for temporary files|正在查找可清理的垃圾|削除できる一時ファイルを検索中
Cleaning temporary files|正在清理垃圾|一時ファイルを削除中
Cleaning|正在清理|クリーンアップ中
Nothing to clean|没有找到可自动清理的垃圾|自動で削除できるファイルはありません
Selected cleanup|已选清理项目|選択したクリーンアップ対象
Check what can be cleaned|先扫描 C 盘|C: をスキャンして確認
The scan only checks files.|扫描只查看文件，不会删除任何内容。|スキャンではファイルを確認するだけです。
Temporary files and cache selected for cleanup.|这是已勾选的临时文件和缓存大小。|選択済みの一時ファイルとキャッシュの容量です。
Select the files you want to clean.|你可以查看可清理文件，再勾选要删除的项目。|クリーンアップ対象を確認し、削除する項目を選択してください。
Scan again|重新扫描|再スキャン
Clean selected junk|清理所选垃圾|選択した不要ファイルを削除
See cleanable files|查看可清理文件|クリーンアップ対象を確認
Reviewed files|可清理文件|クリーンアップ対象
Personal files and Recycle Bin|个人文件与回收站|個人ファイルとごみ箱
See my large files|查看我的大文件|自分の大きいファイルを確認
Space files|我的大文件|自分の大きいファイル
My videos|我的视频|自分の動画
My pictures|我的照片与图片|自分の写真と画像
View files ›|查看文件 ›|ファイルを表示 ›
Largest files first. Select only what you no longer need.|已按大小从大到小排列，只勾选你确定不再需要的文件。|大きい順に表示しています。不要なファイルだけを選んでください。
Move selected to Recycle Bin|将勾选文件移入回收站|選択したファイルをごみ箱へ移動
Recycled files keep using space until you empty the Recycle Bin.|移入回收站后仍占空间。检查无误后，清空回收站才会腾出空间。|ごみ箱を空にすると、移動したファイルの領域が解放されます。
No personal files are available to remove.|没有找到可移入回收站的个人文件。|ごみ箱に移動できる個人ファイルがありません。
Scan details|扫描详情|スキャンの詳細
Review selection|预览选中文件|選択内容を確認
Windows Storage|Windows 存储设置|Windows ストレージ設定
Recycle Bin|回收站|ごみ箱
Capacity|磁盘总容量|ディスク容量
Used|已使用|使用済み
Available|可用空间|空き容量
Safe candidates|已审查清理候选|確認済みの候補
Review files|待人工确认|要確認のファイル
Files scanned|已扫描文件|スキャン済みファイル
Last cleanup|上次清理|前回のクリーンアップ
Skipped paths|跳过的路径|スキップしたパス
Ready to scan|等待扫描|スキャン待機中
Scanning|正在扫描|スキャン中
Scan complete|扫描完成|スキャン完了
Scan cancelled|扫描已取消|スキャンを中止しました
All|全部|すべて
Selected|已选|選択
Name|名称|名前
Type|类型|種類
Size|大小|サイズ
Modified|修改时间|更新日時
Safety|安全状态|安全性
Path|完整路径|フルパス
Group|分组|グループ
Video|视频|動画
Image|照片与图片|写真と画像
Audio|音频|音声
Document|文档|文書
Archive|压缩包|アーカイブ
Installer|安装包|インストーラー
Other|其他文件|その他
Downloads|下载文件|ダウンロード
Large files|大文件|大きいファイル
Duplicates|重复文件|重複ファイル
Find duplicates|检测重复文件|重複ファイルを検索
Hashing duplicates|正在检测重复文件|重複を検索中
Duplicate groups|重复文件组|重複グループ
Search by name or path|按名称或路径搜索|名前またはパスで検索
Custom minimum (MiB)|自定义下限 (MiB)|最小サイズを指定 (MiB)
Select visible|勾选当前列表|表示中を選択
Clear visible|取消当前勾选|表示中の選択を解除
Open file|打开文件|ファイルを開く
Open folder|打开所在目录|フォルダーを開く
Preview|预览缩略图|サムネイル
Safe|绿色 · 已审查垃圾|緑 · 確認済みの不要ファイル
Cache|蓝色 · 可重建缓存|青 · 再生成可能なキャッシュ
Personal|橙色 · 个人文件|橙 · 個人ファイル
Review|橙色 · 仅分析|橙 · 分析専用
Protected|红色 · 受保护|赤 · 保護対象
Browser|浏览器|ブラウザー
UserTemp|用户临时文件|ユーザー一時ファイル
WindowsTemp|Windows 临时文件|Windows 一時ファイル
ErrorReports|系统错误报告|システムエラーレポート
CrashDumps|崩溃转储|クラッシュダンプ
Thumbnails|缩略图缓存|サムネイルキャッシュ
Update downloads|更新下载缓存|更新ダウンロードキャッシュ
Old logs|过期系统日志|古いシステムログ
Installation leftovers|系统安装残留|システムインストールの残存データ
Windows-managed|由 Windows 管理|Windows で管理
Folders by size|文件夹占用|フォルダーの使用量
File types|文件类型占比|種類別の割合
Largest files|大文件排行|大きいファイル順
App cache usage|软件缓存占用|アプリキャッシュの使用量
Logical file sizes|逻辑文件大小|論理ファイルサイズ
Estimated allocated bytes|预计可腾出|解放される容量の見込み
Selected logical size|选中文件逻辑大小|選択したファイルの論理サイズ
Clean|确认清理|実行
Recycle selected files|确认移入回收站|選択したファイルをごみ箱へ
Permanently delete selected personal files|永久删除所选个人文件|選択した個人ファイルを完全に削除
Permanently delete|确认永久删除|完全削除を確認
Personal files will be permanently deleted and cannot be restored from the Recycle Bin.|这些个人文件会被永久删除，无法从回收站还原。|これらの個人ファイルは完全に削除され、ごみ箱から復元できません。
Permanent reviewed-file deletion|永久删除已审查的垃圾及缓存|確認済みファイルを完全に削除します
Recycle selected personal files. This does not free disk space.|移入回收站的个人文件仍占用磁盘空间。|ごみ箱に移した個人ファイルは引き続き領域を使用します。
Nothing selected|尚无可处理的选中文件|処理できるファイルが選択されていません
Leave at least one unselected file in every duplicate group.|请为每个重复组至少留下一份未勾选文件。|各重複グループで少なくとも1件の選択を解除してください。
Cleanup complete|清理完成|クリーンアップ完了
Deleted|已删除|削除済み
Recycled|已移入回收站|ごみ箱に移動済み
Skipped|已跳过|スキップ
Observed C: free-space change|C: 可用空间实测变化|C: 空き容量の実測変化
Registered app found|发现已安装软件线索|インストール情報あり
Unconfirmed · read only|用途待确认 · 只读|未確認 · 読み取り専用
Light|浅色|ライト
Dark|深色|ダーク
Language|语言|言語
Theme|主题|テーマ
Protected folders, one per line|保护目录，每行一个|保護フォルダー (1行に1件)
Excluded folders, one per line|扫描排除目录，每行一个|除外フォルダー (1行に1件)
Confirm verified cleanup twice|二次确认已审查垃圾清理|確認済みファイルの削除を再確認
Save settings|保存设置|設定を保存
Import rule file for analysis|导入只读分析规则|分析専用ルールを読み込む
Roll back imported rules|回退导入规则|追加ルールを元に戻す
Check upstream rules|查看上游规则更新|上流ルールの更新を確認
Rule changes apply after rescanning.|规则更新在重新扫描后生效。|ルールは再スキャン後に有効になります。
Use a normalized local drive path on each line.|每行请输入一个规范的本地磁盘路径。|各行に正規化されたローカルパスを入力してください。
Application storage and possible leftovers are read-only here.|软件占用及疑似残留在此仅供分析。|アプリ領域と残存候補は分析専用です。
Scanning requires read access. Links and inaccessible paths are skipped.|扫描需要读取权限，目录链接和无权访问的路径会跳过。|読み取りアクセスが必要です。リンクやアクセス不能なパスはスキップします。
Windows-managed entries can be reviewed in Windows Storage.|更新下载、旧日志和安装残留可在 Windows 存储设置中查看和清理。|更新キャッシュ、古いログ、インストール残存データは Windows のストレージ設定で確認できます。
Data protection changes invalidate the current scan.|保护或排除目录变更后需要重新扫描。|保護または除外フォルダーの変更後は再スキャンが必要です。
""".Split('\n', StringSplitOptions.RemoveEmptyEntries)
    .Select(line => line.TrimEnd('\r').Split('|')).ToDictionary(row => row[0], row => row);

    public static string Get(string key) => Strings.TryGetValue(key, out var row)
        ? row[Language == "ja" ? 2 : Language == "zh" ? 1 : 0] : key;
}
