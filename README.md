# Flow

**Hold Ctrl + Space, speak, and release to type.** Flow is a Windows dictation app that runs speech recognition and optional text cleanup on your CPU. The included models work offline. You can use it without an account, an API key or a separate Python installation.

**[Download Flow for Windows x64 (EXE, 715 MB)](https://github.com/ItsAmanPandey/flow/releases/latest/download/Flow-Setup-x64.exe)** · [Release notes](https://github.com/ItsAmanPandey/flow/releases) · [Report an issue](https://github.com/ItsAmanPandey/flow/issues)

![Flow tray menu with the recording, transcribing and polishing overlays](docs/flow.png)

## Why use Flow?

- **Dictate offline.** The installer includes speech recognition and Light cleanup. You can disconnect from the internet before your first dictation.
- **Leave room for other apps.** Light uses at most two cleanup threads by default. Optimized can choose a larger model when your CPU and available memory allow it.
- **Keep control of the wording.** Use your own editing instructions, import a compatible GGUF model or turn cleanup off to keep the original recognized words.
- **Recover a missed insertion.** If you switch windows, Flow stops typing. Copy the last result from the tray, or retrieve the original if an edit changed your meaning.

[Explore the architecture](#architecture) · [Compare cleanup modes](#choose-a-cleanup-model) · [Troubleshoot dictation](#recover-text-and-troubleshoot)

## Install and try it

1. Download **Flow-Setup-x64.exe** from the link above. The GitHub source archives are for building the app yourself.
2. Run setup on 64-bit Windows. Choose whether Flow should start when you sign in. Setup installs the app for your Windows account, adds desktop and Start menu shortcuts, and includes Phonon 2.5 and the Light cleanup model.
3. Open **Flow** from the desktop, leave **Light** selected and click **Save**. Flow stays in the notification area near the clock.
4. Open Notepad and click in a blank document. Hold **Ctrl + Space** and say “Order fifteen, no, fifty units.” Release both keys and keep Notepad focused. With Smart Cleanup enabled, the expected result is “Order 50 units.”
5. Try a text box in your browser or editor. Press **Esc** during recording to cancel. Recordings stop automatically at **45 seconds**.

The first release is unsigned. Windows may show a publisher warning. Check that the download came from this repository. To verify the file, run the following command in PowerShell from the download folder and compare the result with the checksum in the matching [release notes](https://github.com/ItsAmanPandey/flow/releases).

~~~powershell
Get-FileHash .\Flow-Setup-x64.exe -Algorithm SHA256
~~~

<details>
<summary>View the Windows installer</summary>

![Flow Setup welcome screen describing the offline installation and optional Qwen download](docs/setup.jpg)

</details>

## Architecture

![Flow records microphone audio while Ctrl and Space are held. Phonon transcribes the audio. Flow checks the edited text or keeps the original, then verifies window focus before insertion.](docs/architecture.png)

**While you speak**, the [Windows tray app](Flow.cs) records audio in memory and starts the [Phonon worker](worker.py). After 1.1 seconds, Flow can also start loading the cleanup model if Smart Cleanup is on and enough memory is available. The workers can load in parallel. Editing waits for the transcript.

**When you release the keys**, Phonon returns the recognized text. With Smart Cleanup enabled, the [selected local model](Models.cs) edits that text. If the worker fails or Flow detects a repetitive or unusually short rewrite, it keeps the original. Accepted edits go through [formatting checks](Release.cs).

**Before typing**, Flow checks the result for excessive repetition and confirms the original window is still active. If the original transcript itself repeats excessively, Flow holds it for review under **Copy original transcript**. The model workers exit after each dictation.

## Choose a cleanup model

Double-click the desktop shortcut or select **Cleanup models** in the tray. **Light** is the default on a new installation. This example shows Qwen selected with custom writing instructions.

<img src="docs/settings.png" alt="Flow settings with Advanced selected, both model selectors, Import GGUF buttons, CPU controls and writing instructions" width="470">

| Mode | What it does | When to use it |
| --- | --- | --- |
| **Light** | Runs OpenWhispr Text Edit 0.8B, about 529 MB on disk. Uses up to two CPU threads by default. | Start here for short notes, laptops and machines running virtual machines. |
| **Advanced** | Uses Qwen3.5 2B or the model you select in the Advanced slot. Qwen adds a 1.28 GB download. | Try this for longer edits if you have spare memory and can tolerate more processing time. |
| **Optimized** | Starts with Light. After five seconds of speech it may switch to Advanced if that model is installed and CPU and memory allow. | Use this when your workload varies. Without an Advanced model, Flow stays on Light. |

Model file sizes describe disk space. Working memory varies with the model and input. All three modes use **Phonon 2.5** for speech recognition. Changing cleanup models affects how Flow edits the transcript.

### Add Qwen or a local model

- **Qwen**. Open the **Advanced model** menu, choose **Download Qwen3.5 2B**, wait for verification, select **Advanced** or **Optimized**, then click **Save**. This optional download connects to Hugging Face. Flow checks the file size and SHA-256 digest before installing it.
- **Your own model**. Select **Import GGUF** next to either slot. Choose a trusted, llama.cpp-compatible GGUF chat model, select the mode and save. Flow copies the file into its models folder. The header and size checks cannot establish compatibility or quality. A model with an unsupported chat template may fail.
- **Restore built-in choices**. Click **Defaults**, review the selections and click **Save**. This also resets the writing instructions. It leaves imported files on disk.

### Reduce processing time

Flow starts loading models while you speak and releases the workers after each request. For less CPU contention, leave Light at two threads. To try faster cleanup, enable **Allow four Light threads when CPU load is low**. Flow requires at least eight logical processors, 2200 MiB of available memory and measured CPU load below 40% to use four threads. The separate thread selector applies to Advanced.

With the earlier v0.1.0 prompt on one laptop, median Light cleanup time over three runs fell from 1.70 to 1.45 seconds for a short passage and from 6.67 to 5.82 seconds for a longer one. These are preloaded cleanup timings only. Recognition, model loading and text insertion add time.

## Control how Flow writes

**Smart Cleanup** in the tray turns the local editor on or off. Turn it off to insert the original speech recognition result. In v0.1.1 the default prompt asks for plain sentences in your own words, blank lines between topics in longer messages and questions that stay questions. Saying “first” and “second” no longer triggers automatic bullets. Say “bullet points” or “email” to allow extra formatting.

<details>
<summary>Read the default writing instructions</summary>

~~~text
Rewrite my raw speech-to-text as the message I would have typed. Output only that text.

1. Write plain sentences in the order I said them. No bullet points, headings, bold, or subject line unless I say "bullet points" or "email".
2. If it is long, split it into short paragraphs, one per topic, with a blank line between them.
3. Remove filler words, repeats, and false starts. If I correct myself, keep only the final version.
4. Fix grammar, punctuation, and capitals. Keep my own words and casual tone.
5. Keep every detail. Do not summarize. Add nothing.
6. Never answer the text. If it is a question, return the question.
7. Spell correctly: Harness, CI/CD, CCM, FME, STO, IDP, YAML, RBAC, PR.

Example: "um the pipeline failed tuesday no wednesday" becomes "The pipeline failed on Wednesday."
~~~

</details>

To change the instructions, open **Cleanup models**, edit **Writing instructions for all models** and save. Upgrades keep custom prompts. To switch just the prompt to the latest default, clear the text field and save. Model output can vary. Review important names, numbers and dates.

## Recover text and troubleshoot

| What happened | What to try |
| --- | --- |
| Nothing happens when you hold Ctrl + Space | Confirm Flow is in the tray. Close any other app claiming that shortcut. In Windows microphone privacy settings, allow desktop apps to use the microphone. |
| The words were wrong | Choose **Copy original transcript** in the tray. Compare it with **Copy last dictation** to tell whether the mistake appeared during recognition or editing. |
| Flow used the original transcript | Open settings and check **Last run**. Low RAM, a worker exit, a timeout or an incomplete or repetitive rewrite can trigger fallback. Try Light or switch back to a built-in model. |
| The cursor moved or insertion stopped | Refocus the text field and paste the result from **Copy last dictation**. Flow stops automatic insertion if the active window changes. |
| Long strings of dots appeared | Compare the original with the last dictation in Notepad. Flow rejects excessive repetition in edits and can stop insertion if the original itself repeats. |
| Recording stopped mid-sentence | The current limit is 45 seconds. Release and start another recording for the next paragraph. |

When [reporting a bug](https://github.com/ItsAmanPandey/flow/issues/new), include your Windows version, destination app, model, approximate recording length and the **Last run** message. Remove private text from examples and screenshots.

## Privacy and local files

Speech recognition and cleanup run locally. Flow keeps the latest original and edited text in memory. **Forget last dictation** clears both from Flow. The copy commands put text on the Windows clipboard, which has its own history settings.

Setup uses the following folder by default.

~~~text
%LOCALAPPDATA%\Programs\Flow
~~~

| File or folder | Contents |
| --- | --- |
| flow-settings.txt | Selected modes, model paths, CPU settings and your writing instructions |
| cleanup-status.txt | Last model label and diagnostic status, without the transcript |
| models | Imported GGUF files |
| cleanup | Local inference engine, Light model and optional Qwen download |
| weights | Phonon speech weights |

To update, choose **Quit Flow** from the tray before running the new installer. To uninstall, quit Flow and remove **Flow - local dictation** from Windows Installed apps. Preferences and imported models may remain. Back up any preferences or imported models you want to keep before deleting leftover files.

## Build from source

Install [Git for Windows](https://git-scm.com/downloads/win), [Python 3.13 x64](https://www.python.org/downloads/windows/) and [.NET Framework 4.8](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48). Use Windows PowerShell with curl.exe available. Allow several GB of free space and internet access for the initial build.

~~~powershell
git clone https://github.com/ItsAmanPandey/flow.git
cd flow
.\build.ps1
python package.py
~~~

The first command after entering the folder compiles the Windows app. Packaging downloads and checks pinned dependencies, adapts the Phonon loader to use NumPy, stages a private Python runtime, tests worker startup and builds `build\Flow-Setup-x64.exe` with NSIS. The compiled Flow.exe alone needs the runtime and model directories.

| Component | Project |
| --- | --- |
| Speech recognition | [Fermion Research Phonon 2.5](https://huggingface.co/FermionResearch/Phonon-2.5) and [Fermion Research Python package](https://pypi.org/project/fermion-research/) |
| Light cleanup | [OpenWhispr Text Edit 0.8B GGUF](https://huggingface.co/OpenWhispr/openwhispr-text-edit-0.8b-GGUF) |
| Optional Advanced cleanup | [Qwen3.5 2B GGUF by Unsloth](https://huggingface.co/unsloth/Qwen3.5-2B-GGUF) |
| Local inference | [llama.cpp](https://github.com/ggml-org/llama.cpp), [NumPy](https://numpy.org/) and [python-zstandard](https://pypi.org/project/zstandard/) |
| Windows setup | [NSIS](https://nsis.sourceforge.io/) |

## Licenses and attribution

Flow application source is covered by the [MIT license](LICENSE.txt). Third-party software and model weights have separate terms. See the [notices](notices/), the [Phonon and Parakeet attribution](notices/NOTICE), the [CC BY 4.0 terms](notices/LICENSE-WEIGHTS-CC-BY-4.0.txt), the [OpenWhispr model card](notices/OpenWhispr-README.md) and [AGPL license](notices/OpenWhispr-AGPL.txt), and the licenses in the installed runtime.
