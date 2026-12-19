# StudyNest for Linux

A rewrite of the StudyNest window for Linux using [Avalonia UI](https://avaloniaui.net/). The Windows app
(Windows Forms) in the folder above is **not changed**, except for one line (see step 1).

## 1. One-time change in the Windows project

The Windows project compiles every `.cs` file below its folder, so it would also try to compile this folder.
Add this line inside an `<ItemGroup>` in the **root** `Studynest.csproj`:

```xml
<Compile Remove="linux\**" />
```

For example:

```xml
<ItemGroup>
  <PackageReference Include="Microsoft.Data.Sqlite" Version="11.0.0" />
  <Compile Remove="linux\**" />
</ItemGroup>
```

## 2. Run it

You need the .NET 10 SDK (the same one the Windows project uses).

```bash
cd linux
dotnet run
```

## 3. Make a standalone Linux build

```bash
cd linux
dotnet publish -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -o publish
./publish/StudyNest
```

## What is shared and what is new

| Part | Where | Status |
|------|-------|--------|
| Notebooks, pages, marks, drawings (data) | `../Models` | **Shared** (linked, not copied) |
| Database, locks, trash, search rules | `../Services` | **Shared** (linked, not copied) |
| Calendar reminders storage | `../ModernUI/ReminderStore.cs` | **Shared** (linked, not copied) |
| Windows, screens, controls, dialogs | `linux/` | **Rewritten** for Avalonia |

Because the data code is shared, the Linux app uses the same database format. Your notes live in
`~/.config/StudyNest/` (`studynest.db` and `reminders.json`). To bring your Windows notes over, copy those two
files from `%AppData%\StudyNest\` on Windows into that folder.

## Folder guide

```
linux/
  Program.cs, App.axaml(.cs)   start-up
  Theme/                       colors (Palette) and vector icons (Icons)
  Controls/                    pill button, sidebar row, page card, calendar, drawing canvas, ...
  Editor/                      the page editor: text + bold/italic/underline/highlight marks
  Dialogs/                     name/password/confirm popups and the drawing window
  Views/                       the main window, one file per screen
```

## Known differences from the Windows version

- Pressing B / I / U / Highlight with **no text selected** turns the style on for the text you type next.
  Pressing it again before typing turns it off. (Turning a style off in the middle of an already styled word
  works by selecting the text first.)
- Icons are drawn from vector paths, because the Windows icon font does not exist on Linux.
- "Save as PNG" in the drawing window needs a file dialog; on very minimal desktops without one it shows an error
  message instead.
