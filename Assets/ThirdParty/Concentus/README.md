# Concentus (Opus codec, pure C#)

Used by the proximity voice chat to compress microphone audio.

- Source: https://github.com/lostromb/concentus (CSharp/Concentus, commit 3885c4e, v2.2.2), MIT/BSD-style license in LICENSE.txt
- Changes: removed the optional native-library layer (`Native/` folder and its use in `OpusCodecFactory.cs`) and `AssemblyInfo.cs`
  so it is pure managed code on every platform. Nothing else is modified.
