# Duel voice and commentary, audit row 69

Production patch SHA-256 27B32E406F38CBCC71B416718D20BC516351D753CAD90A8D5ED0E193E9D82312. Windows production assembly SHA-256 52CD0B0F5FEA3DCEB7417BB2BC7D3C3DAEFE8C7657F2E53CE4DAE84734F3F429. Independent review accepted the exact production patch. The observer recorded gameplay audio dispatch and clip ownership. Its checker SHA-256 is C4A878A2D4A1DF351A2B6898F4476B28770626F68372E5B1619F643D49F0548B.

Both baseline and updated offensive routes silently dispatched the first shot while the announcer spoke, then played voice and cast effects on the second shot. The baseline stunned defence replaced the current voice after 1.137 s. The updated second attempt preserved it both during commentary (1.137 s) and after commentary (1.134 s), while both shield sounds played. Three ordinary shield reflects during commentary played the separate rebound voice and impact sound. The observer checks game-side audio events.

Accepted archives

- spellfix124-duel-voice-20261210-230715-shield-old-1
- spellfix124-duel-voice-20261210-230715-shield-new-1
- spellfix124-duel-voice-20261210-230715-shield-new-2
- spellfix124-duel-voice-20261210-230715-stun-new-1
- spellfix124-duel-voice-20261210-230715-stun-new-2
- spellfix128-duel-voice-followup-20261210-231604-offence-cover-old-1
- spellfix128-duel-voice-followup-20261210-231604-offence-cover-new-2
- spellfix128-duel-voice-followup-20261210-231820-stun-old-1
