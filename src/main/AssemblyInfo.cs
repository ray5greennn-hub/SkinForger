using MelonLoader;

// SkinForger.Main (authored) — the replacement for SkinForger.Melon.dll.
// Deployed since 2026-11-19. The old Cecil-built Main is not distributed any more: deploying both at
// once would register the type SkinForger.SkinForgerMod twice.
[assembly: MelonInfo(typeof(SkinForger.SkinForgerMod), "SkinForger", "1.2.0", "雷茂教主Ray5Green")]
[assembly: MelonGame(null, "MuseDash")]
// Core 用 -10000 抢在最前面注册库解析器；Main 紧随其后，这样模组列表里
// SkinForger 就挨着 SkinForger Core，而不是按字母掉到一堆模组后面（玩家 2026-12-04）。
[assembly: MelonPriority(-9999)]
