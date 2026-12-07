# 以心伝心ゲーム（Unity / unityroom 版）

unityroom に投稿して遊べる Unity 版です。シーンにオブジェクトを置かなくても、起動すると自動で画面が組み立てられます。

## 必要なもの

- Unity 6（6000.x）または Unity 2022.3 LTS
- Unity Hub でそのバージョンに **Web Build Support（WebGL Build Support）** を追加しておく

## 1. プロジェクトに入れる

1. Unity Hub で新しいプロジェクトを作る（テンプレートは「Universal 2D」「2D」など何でもOK）
2. このリポジトリの `UnityProject/Assets/IshinDenshin` フォルダを、作ったプロジェクトの `Assets` フォルダにコピーする
3. Unity に戻ると自動でセットアップされます（`Assets/IshinDenshin/Scenes/Main.unity` が作られ、unityroom 用の設定になります）
   - うまくいかないときはメニュー **以心伝心 → 1. セットアップ** を実行してください

## 2. エディタで動作確認

▶ Play を押して、名前を入れて **「ひとりで練習（ボット2人と遊ぶ）」** を押すと、1ラウンドの流れを確認できます。

※ エディタでは通信できません。友だちとの対戦は WebGL ビルド（unityroom）で動きます。

## 3. unityroom 用にビルド

メニュー **以心伝心 → 2. unityroom 用に WebGL ビルド** を実行します。
次の設定は自動で入ります（unityroom の指定どおり）。

- Compression Format：**Gzip**
- Decompression Fallback：**オフ**
- Development Build：**オフ**

ビルドが終わると `Builds/unityroom/Build` フォルダが開きます。中の 4 つのファイルをアップロードに使います。

- `unityroom.loader.js`
- `unityroom.data.gz`
- `unityroom.framework.js.gz`
- `unityroom.wasm.gz`

## 4. unityroom に投稿

1. unityroom で新しいゲームを作る
2. 「WebGL設定」で Unity のバージョンを選び、画面サイズは **540 × 960（縦長）** がおすすめ
3. 「WebGLアップロード」で上の 4 ファイルを登録
4. 公開設定をして完成

## 5. GitHub Pages でも遊ぶ（任意）

メニュー **以心伝心 → 3. GitHub Pages 用に WebGL ビルド** を実行し、GitHub リポジトリ（`unity-room-Isindensin`）のフォルダを選びます。
リポジトリの `unity/` フォルダにビルドが出力されるので、それを GitHub に push します（GitHub Desktop や、GitHub の「Add file → Upload files」でフォルダごとアップロードでもOK）。

- 遊べる URL：`https://ykengo1020-bit.github.io/unity-room-Isindensin/unity/`
- GitHub Pages は `.gz` をそのまま配信できないので、このメニューでは「Decompression Fallback：オン」でビルドし、終わったら unityroom 用の設定に戻します。

## あそびかた

1. ホストが「部屋を作る」→ 表示された **5 文字の部屋コード** を友だちに伝える
2. 友だちは同じ unityroom のページを開いて、コードを入れて「部屋に参加する」
3. ホストが待機室でルールを決めて「ゲーム開始」
4. お題に手書きか文字で答える → 全員の答えを公開 → そろったかどうかをホストが「成功 / 失敗」で判定
5. 成功で1点、全員成功ならボーナス2点。最後にランキングと「いちばん心がそろったお題」を表示

### お題の出し方（ホストが選ぶ）

| モード | 内容 |
| --- | --- |
| ランダム | 選んだジャンルからランダムに出題。ホストも含めて誰もお題を知らない |
| ホストが出す | ホストが毎回お題を選ぶ・書く（お題ノートからも選べる） |
| みんなで持ち寄り | 全員が決まった数のお題を出し、全部まぜてランダムに出題。誰のお題かは公開まで秘密 |

- ジャンルはいくつでも選べます（「すべて」も可）。
- 持ち寄りモードでは「1人が出すお題の数」と「まぜるジャンルのお題の数」も決められます。ラウンド数を「全部」にすると山札を全部遊びます。足りないときはジャンルのお題で補います。
- ラウンド数（1〜30）と制限時間（10〜180秒）は **ダイヤル** で決めます。回すと「サクッとおためし」「じっくり描ける」など雰囲気の言葉が変わります。

### お題ノート

ホーム画面の「お題ノート」で、自分のお題を作って保存できます（この端末に保存）。
持ち寄りのときや、ホストがお題を出すときに「ノートから選ぶ」ですぐ使えます。持ち寄りの「おまかせで埋める」も、まずノートのお題を使います。

## しくみ

| ファイル | 内容 |
| --- | --- |
| `Scripts/IshinGame.cs` | 画面・進行・通信の本体（起動時に自動で作られる） |
| `Scripts/GameHost.cs` | ホストが持つゲームのルール（得点・判定・ラウンド進行） |
| `Scripts/DrawPad.cs` | 手書きキャンバス（色・太さ・消しゴム・戻す・やり直し） |
| `Scripts/UIKit.cs` | 画面パーツ（角丸・ボタンなど） |
| `Scripts/Topics.cs` | お題リスト（自由に追加できます） |
| `Scripts/Models.cs` / `Json.cs` | 通信データ |
| `Scripts/NetBridge.cs` | C# とブラウザの橋渡し |
| `Plugins/WebGL/IshinNet.jslib` | 通信（PeerJS / WebRTC）と日本語入力ダイアログ |
| `Plugins/WebGL/IshinPeer.jspre` | PeerJS 本体（ビルドに埋め込み） |
| `Editor/IshinSetup.cs` | セットアップとビルドのメニュー |
| `Resources/IshinFont.ttf` | 日本語フォント（M PLUS Rounded 1c Bold） |

- 通信は WebRTC（PeerJS）。部屋コードの受け渡しに PeerJS の無料公開サーバーを使うので、サーバーの用意は不要です。
- ホストの画面がゲームの状態を管理します（計画書の「ホストがゲーム状態を管理」方式）。回答は公開まで他の人に送られません。
- 日本語入力は Unity の入力欄だと打てないことがあるため、HTML の入力ダイアログを使っています。
- Unity 版はお題モードなどに対応した独自の通信形式なので、ブラウザ版（GitHub Pages のトップ）とは別の部屋になります。

## 注意

- ホストは遊んでいる間、ページを閉じたり、別のタブやアプリに切り替えたりしないでください（ゲームが止まります）。
- 学校や会社のネットワークなど、WebRTC がブロックされている環境ではつながらないことがあります。

## ライセンス

- フォント：M PLUS Rounded 1c（SIL Open Font License 1.1）→ `Licenses/IshinFont-OFL.txt`
- PeerJS（MIT License）→ `Licenses/PeerJS-LICENSE.txt`
