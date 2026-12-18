# MoleShell

[한국어](../README.md) · [English](#english) · [日本語](#日本語)

## English

![MoleShell home screen in English](home-en.png)

[Download the Windows x64 installer](https://github.com/pnpcrow/MoleShell/releases/latest/download/MoleShell-Setup-x64.exe), run it and choose **English** in the upper-right corner of the [first screen](../installer/preview-en.png). The same installer supports Korean and Japanese. Updates and repairs start in the language used during installation.

The app has its own language setting. Open **Settings** with **Ctrl+,** and choose **Display language → English**. The default follows the Windows display language and falls back to English.

- Open PowerShell or Command Prompt from Home. Closing the window keeps sessions running. Click the tray icon to return.
- Choose **Create a profile** to save a command. Leave the command blank to start an interactive shell. Use automation to start a session when MoleShell starts, when another app opens, or when you send a named event.
- Changing the interface language preserves open tabs and commands. Shell output follows the shell's own language settings.
- Save your work before an update, repair or reinstall. Setup asks MoleShell to quit, then forces it to close if it is still running after 15 seconds. This ends terminal sessions and SSH tunnels. To quit first, choose **Quit MoleShell** from the tray menu. If setup closes the app, you can select **Restart app** on the last screen.

## 日本語

![MoleShell の日本語ホーム画面](home-ja.png)

[Windows x64 用インストーラー](https://github.com/pnpcrow/MoleShell/releases/latest/download/MoleShell-Setup-x64.exe)をダウンロードして実行し、[最初の画面](../installer/preview-ja.png)の右上で **日本語** を選びます。同じファイルで韓国語と英語も選べます。更新や修復の際は、前回のインストールで選んだ言語が優先されます。

アプリの表示言語は個別に設定できます。**Ctrl+,** で設定を開き、**表示言語 → 日本語** を選択します。初期設定では Windows の表示言語に従い、対応していない言語の場合は英語で表示します。

- ホームから PowerShell またはコマンド プロンプトを開きます。ウィンドウを閉じてもセッションは続きます。トレイのアイコンをクリックすると、元のタブに戻れます。
- **プロファイルを作成** でコマンドを保存できます。空欄にすると対話型シェルが開きます。MoleShell の起動時、指定したアプリの起動時、またはイベントの受信時に自動実行できます。
- 表示言語を変更しても、開いているタブや入力中のコマンドはそのままです。シェルの出力言語はシェル側の設定に従います。
- 更新、修復、再インストールの前に作業内容を保存してください。終了要求から15秒後も MoleShell が動作している場合、インストーラーはアプリを強制終了します。ターミナルセッションと SSH トンネルは切断されます。先に終了するにはトレイのメニューから **MoleShell を終了** を選択します。インストーラーがアプリを終了した場合は、完了画面で **アプリを再起動** を選べます。
