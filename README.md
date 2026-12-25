# Українізатор Ratchet & Clank: Rift Apart (PC)

Утиліти, що записують український переклад у гру замість однієї з її мов:

- **LocTool** — для перекладача: експортує тексти гри в CSV і збирає з CSV файл мода;
- **UA-Installer** — для гравця: встановлює, оновлює й видаляє мод.

Сам переклад лежить у `translate/uk.csv`. Файлів гри в репозиторії немає.

## Як зібрати

Потрібні Windows x64, .NET SDK 10 і Visual Studio з компонентом «Розробка класичних застосунків на C++»: без нього інсталятор не збереться в один exe.

```powershell
$env:PATH += ";C:\Program Files (x86)\Microsoft Visual Studio\Installer"
dotnet publish src/LocTool -o publish/LocTool
dotnet publish src/Installer -o publish/Installer
```

`LocTool.exe` потребує встановленого [.NET Desktop Runtime 10](https://dotnet.microsoft.com/download/dotnet/10.0). `UA-Installer.exe` не потребує нічого.

## Перекладачеві

1. Запусти `LocTool.exe` і вибери теку гри.
2. Познач мови й натисни «Експортувати в CSV…».
3. Додай у CSV колонку з перекладом. Порожня клітинка лишає оригінальний текст.
4. Вибери, замість якої мови записати переклад, і натисни «Імпортувати CSV і створити мод…».

Якщо теги чи плейсхолдери перекладу не збігаються з оригіналом, поруч із CSV з'явиться список `*.warnings.txt`. Створенню мода це не заважає.

LocTool лише читає теку гри. Якщо `toc` уже змінено модом, оригінальні тексти беруться через `toc.BAK`.

Те саме без вікна:

```powershell
.\publish\LocTool\LocTool.exe --build "<тека гри>" translate\uk.csv en_uk ukrainian.mod | Out-Host
.\publish\LocTool\LocTool.exe --selftest "<тека гри>" | Out-Host
```

`| Out-Host` потрібен, щоб PowerShell дочекався завершення.

## Гравцеві

1. Поклади `UA-Installer.exe` і один файл `*.mod` в одну теку.
2. Закрий гру й запусти інсталятор. Він сам знайде гру в бібліотеках Steam або попросить шлях.
3. У налаштуваннях гри вибери мову тексту «УКРАЇНСЬКА».

Щоб оновити або видалити переклад, запусти інсталятор ще раз.

Інсталятор змінює в теці гри три файли: `toc`, його копію `toc.BAK` і `d\mods\ukrainian`. Інші моди після встановлення перестають працювати. Коли гра оновиться, встанови переклад знову.

## Що де

| Тека | Вміст |
|---|---|
| `src/GameFiles` | бібліотека: `toc`, архіви, таблиці тексту, файл мода, встановлення |
| `src/LocTool` | вікно, CSV, перевірка перекладу, самоперевірка |
| `src/Installer` | консольний інсталятор |
| `docs` | [формат файлів гри](docs/format.md) і [вимоги](docs/requirements.md) |

Це неофіційний проєкт, не пов'язаний із Sony Interactive Entertainment, Insomniac Games чи Nixxes.
