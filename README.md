# Atlas Lite for Windows 11

A small, portable chat window for Ollama. Pick a model, type a message, and watch the reply appear. Atlas Lite leaves out the Mac app’s coding agent, file access tools, and project editor.

## Get started

1. Download [AtlasLite.exe](https://github.com/RelativeModels/AtlasLite/releases/latest/download/AtlasLite.exe) and open it. There is no Atlas installer. The executable is unsigned and Windows may display a warning.
2. If prompted, use **Get Ollama for Windows** to open the [official installer](https://ollama.com/download/windows). Open Ollama and click **↻** in Atlas.
3. Choose an installed chat model. If there are none, Atlas offers to download Llama 3.2 1B through Ollama (about 1.3 GB). Model downloads require internet and are subject to the model provider’s license.
4. Type a message and press **Enter**. Use **Shift+Enter** for a new line, **Escape** to stop, or **Ctrl+N** for a new chat.

Ollama runs separately. The model you choose determines most of the memory, disk, and CPU requirements. Atlas uses the Windows .NET Framework 4.8 runtime and needs no developer tools.

## Conversation and privacy

Atlas keeps one conversation in memory and sends up to 12 previous exchanges with each prompt. Switching models keeps that context. New chat clears the conversation and draft immediately. Closing Atlas also clears them. Atlas does not save chat logs.

Atlas connects to Ollama at `127.0.0.1:11434`. Models with “cloud” in their names are hidden. Use a trusted local model and check your Ollama settings if you need offline operation. Atlas cannot control how Ollama processes requests. Replies are plain text, capped at 2,048 generated tokens or five minutes. Stopped replies stay visible but are left out of subsequent prompts.

## Build

With the .NET 8 SDK, run `dotnet build -c Release`. The standalone executable is in `bin/Release/net48`. The Windows workflow launches it with a simulated Ollama service and tests model selection, streaming, and chat reset.
