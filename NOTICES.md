# Sources
Onyx is built on work by Shrey Vaughn and contributors (MIT, see `LICENSE`). The Swift files named below belong to the original Mac app, which is not in this repository.

Onyx is MIT licensed. It builds on four MIT projects. Their license files are in `Support/` and ship inside the app.
- **[OpenSkydive by nafisfaysal](https://github.com/nafisfaysal/OpenSkydive)**: `Sources/Dive/Speech/` (copied and trimmed).
- **[OpenSkydive by Nexting](https://github.com/Nexting-ai/open-skydive)**: ideas in `Screen.swift` and `Input.swift` (check again before a click, tagged events, stop when the owner takes over).
- **[Freefall](https://github.com/walidboulanouar/freefall)**: command grammar in `Router.swift`, rules in `Safety.swift` (rewritten in Swift). Picture size and quality in `Glimpse.swift`. Ideas for the ChatGPT plan connection in `CodexSession.swift`.
- **[Opensky](https://github.com/saadkamal/opensky)**: spoken clean-up and follow-up scroll in `Router.swift` (rewritten in Swift). Ideas for the ChatGPT plan connection in `CodexSession.swift`.
- **[MARK 58 by FatihMakes](https://github.com/FatihMakes/Mark-LVIII)** (CC BY-NC 4.0, not MIT): ideas only, for the opening and the panels of the Windows dashboard (`windows/src/Onyx.App/Boot.cs`, `Rings.cs`, `Deck.*.cs`): rings that build up from the middle, panels that come in one after another, a place to drop a file, the screen agent. No code, picture, sound or name of it is in this repository.

Downloaded by `Support/setup-speech`, not part of this repository: the NVIDIA Parakeet TDT 0.6B v2 speech model and the `parakeet-mlx` package. Each has its own license.

Onyx is an independent project. It is not made or approved by OpenAI, Anthropic, NVIDIA or Apple.
