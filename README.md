# Atlas Lite for Windows 11

[Download AtlasLite.exe](https://github.com/RelativeModels/AtlasLite/releases/latest/download/AtlasLite.exe) · [Releases](https://github.com/RelativeModels/AtlasLite/releases)

Atlas is a chat-only Windows companion to Atlas for Mac. The executable contains the interface and document readers. You choose where to keep model files. No editor, agent, shell or developer tools are required.

## First launch

1. Save **AtlasLite.exe** on your PC and open it. The build is unsigned, so Windows may show a publisher warning.
2. Choose a drive by its name and free space. **Choose folder** lets you use a specific folder, including an existing Ollama library containing `blobs` and `manifests`. Atlas checks that it can write there.
3. Click **Continue**. Atlas starts Ollama in the background. If it cannot find Ollama in the standard installation folders, the button offers to download the [official Windows runtime](https://github.com/ollama/ollama/releases/tag/v0.40.26) once. The download is about 1.8 GB on x64 or 468 MB on ARM64. Keep extra space on your PC for extraction. Atlas checks the archive’s SHA-256 before unpacking it.
4. If the folder has no models, **Download models** opens automatically. Select a suggestion or type an Ollama model tag, then click **Download**. When it finishes, click **Done** and send a message.

## Storage and startup

- The executable stays where you saved it. Preferences and any runtime Atlas downloads live under `%LOCALAPPDATA%\AtlasLite`. Model weights go in your selected folder. Ollama may also keep small user configuration files in your Windows profile.
- Atlas starts its own local Ollama process on a loopback port. The model folder applies to that process only. Your existing Ollama configuration stays unchanged. Atlas stops its server when you close the app.
- Open the model picker and choose **Download** for more models. Change locations in **Settings → Ollama → Change folder**. Switching folders leaves existing files where they are. Never disconnect a drive while a model is running or downloading. Close Atlas first.
- If the selected drive is missing, reconnect it or choose another folder. Atlas checks the volume identity as well as the path. Use NTFS or exFAT for large models. Some models need more RAM or disk space than others.
- An optional remote server can be configured under **Settings → Ollama**. Its storage is managed remotely. Only use servers you trust. The server receives your messages and attachments. A cloud model can send data off your PC even when connected to a local Ollama server.

## Chat

**Enter** sends a prompt. **Shift+Enter** adds a line. **Esc** stops generation. **Ctrl+N** clears the conversation, attachments and draft. **Ctrl+,** opens Settings. **Ctrl++**, **Ctrl+−** and **Ctrl+0** adjust or reset chat text size.

Use **+** or drop files onto the window. Supported formats include selectable-text PDF, DOCX, XLSX, RTF, UTF-8 text and common images. Save legacy DOC as DOCX first. Images require a compatible Windows decoder and a vision model. The file limit is 24 MB, with up to 2 MB of extracted text per document. Long documents use passages matching the question.

Atlas keeps one conversation in memory. Editing a prompt and resending replaces later replies. Use the copy and regenerate controls below replies. Switching models keeps the chat. Quitting clears it. Atlas saves preferences, style prompts, model names and success indicators locally. Ollama and remote providers may have their own logging policies.

Choose a response style in the toolbar. **Settings → Generation** controls style prompts, instructions, temperature, context, response limits, quick replies, timing, preload and sleep. **Workspace** controls the theme.

## Build and checks

Build with the .NET 8 SDK using `dotnet build -c Release`. The program targets .NET Framework 4.8. Distribute `bin/Release/net48/AtlasLite.exe`. The [Windows workflow](.github/workflows/windows.yml) runs the standalone executable against a mock service and captures screenshots. The [integration workflow](.github/workflows/ollama.yml) downloads Ollama and a small real model, checks a reply and verifies model storage across server restart. See [third-party notices](ThirdPartyNotices.txt).
