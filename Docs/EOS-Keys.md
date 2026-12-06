# EOS keys (online lobbies)

Online lobbies use Epic Online Services. The keys live in
`Assets/SourceFiles/Resources/EOS/EosApiKey.asset`, which is **not in git** (it's in `.gitignore`).

- **Getting the file:** ask Aaron. It's shared privately, not in any public or group channel.
- **Installing it:** put `EosApiKey.asset` (and its `.meta`) in `Assets/SourceFiles/Resources/EOS/`, then reopen Unity or reimport.
- **Without it:** the game still runs, and LAN and direct-IP play work. Only online lobbies are off ("EOS keys missing").
- **Builds:** build only with the file in place, or the build can't use online lobbies.

Never commit this file. If a secret leaks, reset it in the Epic Developer Portal and share the new file.
