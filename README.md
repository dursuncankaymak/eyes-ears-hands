# eyes-ears-hands

**Give your AI agent eyes, ears and hands on Windows.**

One command line program, `eeh.exe`, lets it read the screen, click and type, and hear what the computer is playing.

Any agent that can run a command can use it: Claude Code, Codex, Gemini, or a local model. No server, no Python, nothing left running in the background.

```
> eeh controls -p Notepad
210,176   Edit      Name
146,300   CheckBox  Remember me [unchecked]
132,347   Button    Save

> eeh do -p "My App" "fill Name=Ada" "click Remember me" "click Save" "wait-text Saved 5"
1. fill -> "Name" filled in
2. click Remember me -> CheckBox "Remember me" (mouse not moved)
3. click Save -> Button "Save" (mouse not moved)
4. wait-text Saved 5 -> appeared: 136,126 Saved: Ada (0.2 s)
Window changed by 3.2% (0.5 s)
```

## Why another one

Most computer-use tools send a screenshot after every step. That is slow, costs a lot of tokens, and small local models are bad at it. `eeh` goes from cheap to expensive:

1. **`controls`** lists buttons and boxes by name through Windows accessibility. A few lines of text, no picture.
2. **`read`** reads the screen with the text recognition built into Windows. Works in games and other programs that list no controls.
3. **`look`** saves a picture, for when only a picture will do.

`do` runs many steps in one call and waits for what should appear, so an agent needs one round trip instead of ten. A model without vision can do a lot with steps 1 and 2.

## Install

Download `eeh.exe` from [Releases](../../releases) and put it in a folder on your `PATH`. Windows 10 (2004) or 11, 64-bit. Nothing else is needed.

The program is not code-signed, and it moves the mouse and types, so SmartScreen or an antivirus may warn about it. The releases are built from this source by GitHub Actions and come with a SHA-256 sum. You can also build it yourself (below).

### Tell your agent

- **Agents that support skills**: copy [`skills/eyes-ears-hands`](skills/eyes-ears-hands) into the agent's skills folder (Claude Code: `~/.claude/skills`).
- **Everything else**: put this in the instructions: *"To see or control the screen, use `eeh`. Run it without arguments first to read its help."*

## Commands

| Command | What it does |
|---|---|
| `eeh windows` | Lists open windows |
| `eeh controls -p Notepad` | Buttons and boxes by name, with their state |
| `eeh read -p Notepad` | Text on the screen, with coordinates |
| `eeh look -p Notepad` | Saves a picture of the window, even when it is covered |
| `eeh wait -p Notepad text Saved 10` | Waits for text, for text to go away, for a change or for stillness |
| `eeh do -p Notepad "step" "step"` | Clicks, types, drags, scrolls, waits |
| `eeh listen -s 10` | Describes what the computer is playing: loudness, bass and treble, tempo |

Run `eeh` without arguments for all options and steps.

Useful to know:

- `do ... --then read` reads the screen right after the last step.
- `read --diff` prints only the lines that are new since the last read.
- If a name matches several places, nothing is clicked. The matches are listed and `click Delete #2` picks one.
- `-r x,y,width,height` limits everything to one part of the screen and enlarges small text.
- For full screen games that come out black, add `--screen`.

### Languages

Commands are the same on every computer, so instructions and scripts work everywhere. **Messages** follow the Windows display language: English and Turkish so far, English for the rest. To add one, copy [`src/lang/tr.json`](src/lang/tr.json) and translate it.

**Screen text** is read in the languages of your Windows account. `--ocr-lang ar` picks another one. If Windows does not have it, the message says where to add it.

### Speech to text (optional)

`eeh listen --transcribe` uses [whisper.cpp](https://github.com/ggml-org/whisper.cpp) on your own computer. Set `EEH_WHISPER` to `whisper-cli.exe` and `EEH_WHISPER_MODEL` to a ggml model file.

## Safety

These are built into the program and apply to every agent:

- It does not type into password boxes.
- It does not touch terminals or Windows security prompts, where an agent could give itself more rights.
- It stops when you move the mouse.
- It hides payment card numbers, IBANs and Turkish ID numbers in the text it prints. Pictures from `look` are **not** censored.
- It records what the computer plays, never the microphone.
- It never connects to the internet.

These are safety nets, not a sandbox. An agent with `eeh` can click anything you can, so tell it to ask before it sends, buys or deletes something, and stay near the computer. Text on the screen can also try to give your agent orders: it is data, not instructions.

Do not use it in online games with anti-cheat. Automated input can get you banned.

## Limits

- Windows only.
- Windows run as administrator can only be controlled when `eeh` also runs as administrator.
- Windows text recognition struggles with decorated fonts, tiny icon labels and long runs of the same digit.
- Some Electron apps list no controls the first time. Run `controls` again.

## Build

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet test tests
dotnet publish src -c Release -r win-x64 -o out
```

`tests/window.ps1` opens a small window to try things on.

## License

[MIT](LICENSE). Contains NAudio and the .NET runtime, see [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES.md).

---

**Türkçe:** Yapay zekâ ajanlarının Windows'ta ekranı okumasını, tıklamasını, yazmasını ve bilgisayarın çaldığı sesi dinlemesini sağlayan tek dosyalık program. Windows'unuz Türkçeyse mesajlar Türkçe çıkar. Komutların Türkçeleri de çalışır (`oku`, `bak`, `dugmeler`, `yap "tikla Kaydet"`).
