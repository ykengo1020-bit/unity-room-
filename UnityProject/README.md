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
3. お題に手書きか文字で答える → 全員の答えを公開 → ホストが ○ / × を判定
4. 正解で1点、全員正解ならボーナス2点。最後にランキングと「いちばん心がそろったお題」を表示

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
- GitHub Pages のブラウザ版と同じ通信形式なので、Unity 版とブラウザ版の人が同じ部屋で遊べます。

## 注意

- ホストは遊んでいる間、ページを閉じたり、別のタブやアプリに切り替えたりしないでください（ゲームが止まります）。
- 学校や会社のネットワークなど、WebRTC がブロックされている環境ではつながらないことがあります。

## ライセンス

- フォント：M PLUS Rounded 1c（SIL Open Font License 1.1）→ `Licenses/IshinFont-OFL.txt`
- PeerJS（MIT License）→ `Licenses/PeerJS-LICENSE.txt`
