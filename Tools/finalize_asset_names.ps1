# Debt Dungeon: give the remade sounds, music and effects their final names (Dec 10, Chris/Claude).
#
# Run once from the repo root in PowerShell, with Unity CLOSED:
#     powershell -ExecutionPolicy Bypass -File Tools\finalize_asset_names.ps1
#
# Every file moves together with its .meta (git mv), so the GUID inside the .meta stays the same and every
# prefab, scene and asset that points at it keeps working. Then two files that nothing uses any more are removed.
# Reopen Unity afterwards; it picks up the new names on import.

$ErrorActionPreference = "Stop"
$renames = @(
    @("Assets/_Project/Audio/Music/mus_menu_placeholder.wav",              "Assets/_Project/Audio/Music/mus_menu_theme.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_sword_placeholder.wav",            "Assets/_Project/Audio/SFX/sfx_weapon_sword_swing.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_sword_hit_placeholder.wav",        "Assets/_Project/Audio/SFX/sfx_weapon_sword_hit.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_arrow_placeholder.wav",            "Assets/_Project/Audio/SFX/sfx_weapon_bow_shot.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_arrow_hit_placeholder.wav",        "Assets/_Project/Audio/SFX/sfx_weapon_arrow_hit.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_bolt_placeholder.wav",             "Assets/_Project/Audio/SFX/sfx_magic_bolt_cast.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_bolt_hit_placeholder.wav",         "Assets/_Project/Audio/SFX/sfx_magic_bolt_hit.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_chain_bolt_placeholder.wav",       "Assets/_Project/Audio/SFX/sfx_magic_chain_bolt.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_blink_placeholder.wav",            "Assets/_Project/Audio/SFX/sfx_magic_blink.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_dodge_placeholder.wav",            "Assets/_Project/Audio/SFX/sfx_player_dodge.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_hurt_placeholder.wav",             "Assets/_Project/Audio/SFX/sfx_player_hurt.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_death_placeholder.wav",            "Assets/_Project/Audio/SFX/sfx_player_death.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_gulp_placeholder.wav",             "Assets/_Project/Audio/SFX/sfx_player_drink.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_glass_clink_placeholder.wav",      "Assets/_Project/Audio/SFX/sfx_pickup_potion.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_coin_placeholder.wav",             "Assets/_Project/Audio/SFX/sfx_pickup_coin.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_chest_open_placeholder.wav",       "Assets/_Project/Audio/SFX/sfx_pickup_chest_open.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_move_placeholder.wav",             "Assets/_Project/Audio/SFX/sfx_ui_move.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_click_placeholder.wav",            "Assets/_Project/Audio/SFX/sfx_ui_click.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_error_placeholder.wav",            "Assets/_Project/Audio/SFX/sfx_ui_error.wav"),
    @("Assets/_Project/Audio/SFX/sfx_ui_levelup_placeholder.wav",          "Assets/_Project/Audio/SFX/sfx_ui_levelup.wav"),
    @("Assets/_Project/Art/FX/spr_fx_beam_placeholder.png",                "Assets/_Project/Art/FX/spr_fx_beam.png"),
    @("Assets/_Project/Art/FX/spr_fx_swing_placeholder.png",               "Assets/_Project/Art/FX/spr_fx_swing.png"),
    @("Assets/_Project/Art/FX/spr_fx_spin_placeholder.png",                "Assets/_Project/Art/FX/spr_fx_spin.png"),
    @("Assets/_Project/Art/FX/spr_fx_wall_placeholder.png",                "Assets/_Project/Art/FX/spr_fx_wall.png"),
    @("Assets/_Project/Art/FX/spr_fx_warning_ring_placeholder.png",        "Assets/_Project/Art/FX/spr_fx_warning_ring.png")
)
$removals = @(
    "Assets/_Project/Audio/Music/mus_dungeon_placeholder.wav",   # replaced by the MusicLibrary tracks
    "Assets/_Project/Art/FX/spr_fx_bolt_placeholder.png"         # projectiles now use spr_fx_magic_orb / spr_fx_arrow
)

foreach ($pair in $renames) {
    $from = $pair[0]; $to = $pair[1]
    if (-not (Test-Path $from)) { Write-Host "skip (already done?): $from"; continue }
    git mv $from $to
    git mv "$from.meta" "$to.meta"
    Write-Host "renamed  $to"
}
foreach ($file in $removals) {
    if (-not (Test-Path $file)) { Write-Host "skip (already gone): $file"; continue }
    git rm -q $file "$file.meta"
    Write-Host "removed  $file"
}
Write-Host ""
Write-Host "Done. Open Unity, let it import, then check the Console is clean and commit."
