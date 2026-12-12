# Contra X Launcher · Dev / Merser

[Скачать установщик для Windows / Download for Windows](https://github.com/vgcvgh/contraZH/releases/download/launcher-2026.12.12/ContraX-Launcher-Setup-2026.12.12.zip) · [Код обновлятора / Updater source](https://github.com/vgcvgh/contraZH/tree/merser/launcher)

## Установка

1. Распакуйте архив. Закройте игру и лаунчер. Запустите `ContraX-Launcher-Setup.exe`.
2. Выберите папку установленной игры Zero Hour с Contra X и файлом `Contra_Launcher.exe`.
3. Укажите синхронизированную папку **Dev** или **Merser**, к которой у вас есть доступ. Можно указать обе. Для обновлений запустите Dropbox и дождитесь завершения синхронизации.
4. Нажмите **Install launcher**. Откройте лаунчер, выберите канал и дождитесь **Ready to play**. Для повторной проверки нажмите **Check updates**.

**Dev** получает файлы из выбранной папки разработчиков при запуске лаунчера. **Merser** получает собственную сборку. В версии v152 при доступной папке Dev отдельно подхватывается более свежий пакет Generals Online. Остальные файлы Dev переносятся только в выпусках Merser с включённым `FollowDev` и совместимым движком.

Установщик содержит обновлятор. Игра, содержимое каналов и доступ к Dropbox предоставляются отдельно. Перед сетевой игрой сверьте канал и номер сборки с другими игроками. Кнопка **Restore launcher** в установщике возвращает исходный лаунчер.

## Installation

1. Extract the ZIP, close the game and launcher, then run `ContraX-Launcher-Setup.exe`.
2. Choose your existing Zero Hour installation with Contra X and `Contra_Launcher.exe`.
3. Select the local Dropbox folders you have access to for Dev, Merser or both. Start Dropbox and let syncing finish.
4. Click **Install launcher**, open the launcher, select the channel and wait for **Ready to play**. Use **Check updates** to check again.

Dev checks the supplied developer folder at startup. Merser v152 uses a separate release and can pick up a newer Generals Online package from the Dev folder. Applying other Dev changes requires a Merser release with `FollowDev` enabled and a compatible engine.

The installer supplies the updater. Players need the game, channel files and Dropbox access separately. Match channel and build numbers before multiplayer. **Restore launcher** restores the original launcher.

## Package selection and verification

- The updater compares three- and four-part versions of `genonline_zerohour@<version>.gpk` numerically. Unrelated packages are left alone.
- The installer was tested with Dev build `477ECC542A4F` and package `2026.12.3`. These identify the test setup. The selected folder determines the files used at launch.
- A local CRC error on a Dev model under `Art` can be recovered from installed game data only when its path, size and Dropbox content hash match a validated index at least as recent as the source model. The updater does not rewrite the shared file.
- The game menu and a Tournament Desert Classic skirmish loaded the package. Online matchmaking was not tested.

## Development

See [build instructions](BUILD-EN.txt). Building requires a compatible original launcher supplied locally. This branch contains only the launcher integration and tests. The older source snapshot is in the [Merser catalogue](https://github.com/vgcvgh/contraZH/tree/merser/contributions-v152/contrib/merser/launcher). See the [upstream review index](https://github.com/triatomic/contraZH/issues/342) for separate game changes.

Third-party notices are in [Contra-Launcher-LICENSE.txt](Contra-Launcher-LICENSE.txt) and [Mono-Cecil-LICENSE.txt](Mono-Cecil-LICENSE.txt).
