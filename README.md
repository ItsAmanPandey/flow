# Flow for Windows x64

Local push-to-talk dictation. Use Flow-Setup-x64.exe from a release when available, or follow the build instructions below. Setup includes the runtime and both Light models. No account, API key or separate Python install is required.

## First dictation

1. Run setup and choose whether to launch Flow at sign-in.
2. Open Flow settings, leave Light selected and click Save. Flow stays in the notification area. The desktop and Start menu shortcuts reopen settings.
3. Click in a text field. Hold Ctrl + Space, speak, then release to insert text. Keep the field focused until insertion finishes. Press Esc to cancel. Recording stops automatically at 45 seconds.

Allow desktop microphone access in Windows and check for Ctrl + Space conflicts. If insertion stops, use Copy last dictation from the tray. Try Notepad first. Chat editors may handle line breaks differently.

## Models

Phonon 2.5 recognizes speech in every mode. Flow loads models during recording and releases them after each request.

* **Light** uses OpenWhispr Text Edit 0.8B Q4_K_M with up to two CPU threads. You can allow four threads when CPU load is below 40%, at least 2200 MiB is available and the machine has eight or more logical processors.
* **Advanced** can take longer and needs more memory. Open the Advanced model menu, download Qwen3.5 2B (1.28 GB), choose Advanced and save. The optional download connects to Hugging Face and Flow verifies its SHA-256 hash.
* **Optimized** begins with Light. After five seconds of recording it can switch to an installed Advanced model if CPU load and available RAM allow. Without an Advanced model it uses Light.
* **Import GGUF** copies a trusted local llama.cpp chat model into either cleanup slot. Choose the mode and save. Import checks the header and size. Compatibility and quality vary. Defaults restores the built-in selections and writing instructions.

## Writing and recovery

The editable prompt asks for natural language, preserved names and numbers, no canned introductions, no semicolons or em dashes, and separate bullets for spoken lists. A formatting pass checks ordinal lists after cleanup. Try saying "First, download the installer. Second, choose Light. Third, try dictation in Notepad."

Review important names and numbers. Cleanup may change meaning. If the model fails or Flow detects a repetitive or incomplete edit, it keeps the original. Check Last run in settings. If the original itself contains excessive repetition, Flow stops insertion. Use Copy original transcript in the tray to retrieve it.

Flow keeps the last dictation in memory. It stores preferences in flow-settings.txt and the latest model label and status in cleanup-status.txt. Diagnostics contain no transcript text. Copy commands put text on the Windows clipboard.

Quit Flow from its tray before updating or uninstalling. Removing Flow from Windows Installed apps may leave preferences and imported models under %LOCALAPPDATA%\Programs\Flow.

## Build from source

Use Windows x64, .NET Framework 4.8, PowerShell, curl.exe and Python 3.13 x64. From the extracted source directory run these commands.

    .\build.ps1
    python package.py

Packaging needs internet and several GB of space. It verifies pinned downloads, adapts the Phonon loader to use NumPy, stages the private runtime, checks worker startup and builds build\Flow-Setup-x64.exe using NSIS. Attach the installer separately to the GitHub release. Keep settings, models and personal recordings out of the repository.

## Attribution

The Flow application source uses the MIT license. Dependencies and weights have separate terms. See LICENSE.txt, notices and the bundled runtime licenses before redistribution.

* [Phonon 2.5](https://huggingface.co/FermionResearch/Phonon-2.5) by Fermion Research, CC BY 4.0 weights. See notices/NOTICE for the underlying Parakeet attribution.
* [OpenWhispr Text Edit](https://huggingface.co/OpenWhispr/openwhispr-text-edit-0.8b-GGUF), AGPL-3.0.
* [Optional Qwen3.5 2B GGUF](https://huggingface.co/unsloth/Qwen3.5-2B-GGUF) and [llama.cpp](https://github.com/ggml-org/llama.cpp).
