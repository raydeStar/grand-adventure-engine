# Architecture decisions for The Dungeon Speaks

## One character authority and a campaign transaction

Each campaign member can link to a single standard `players` row in Uncharted mode. Authored gameplay queries exclude these rows. The campaign transaction joins EF to the connection that owns the graph lock. It saves player state, world changes, the action receipt, eligible achievements, narrative notes, and an optional announcement together. The graph position and the standard character room field move in this transaction.

The GM can choose an existing world's rules and item templates before play. The first accepted origin or compatibility turn pins a digest of the rules and templates. Origin proposals select only permitted named item templates and a bounded skill list. The rules bridge implements basic host-driven combat, recorded checks, equipment, recovery items, bounded common loot, and XP. Enemy HP is stable per creature and campaign, with a single engaged player per encounter. Creature victory is the configurable irreversible operation. This bridge uses the standard character, equipment and probability helpers and a small campaign adapter for transactional combat.

## Discord identity and messages

The trusted gateway supplies the sender and channel. A GM links a verified sender to an existing campaign account. A durable selection binds future DMs to the selected campaign, and an immutable mapping binds each delivered snowflake to that campaign and actor. The turn receipt derives its ID from the snowflake. Duplicate messages can recover the result after a scene changes without applying the mutation again. The private reply claim and public announcement claim prevent duplicate sends across app hosts. Each claim precedes the external send, so a Discord failure can lose a notification while the authoritative scene, sheet and journal retain the result.

Uncharted input uses DMs. The announcement opt-in accepts only host-authored event categories from shared scenes. It sends no player text, model prose, private names, or unvisited location names. Mentions are disabled. The announcement channel is explicitly configured by the GM.

## Human handoff and bounded memory

The GM dossier shows member scenes, accepted origins and hooks, private character sheets, local entities, history, and outstanding reviews. Campaign and individual pauses use the same gate for both transports. Private handoff notes stay in the dossier. The GM can stage a bounded intervention against an observed place and explicitly approve it or decline it. The GM can name a shared rendezvous, hold a tabletop session, and resume async play with the same campaign characters.

A model response can supply short labels for concept, joke, motive, thread and narrative device. The host records a committed consequence. Subsequent model calls get at most six eligible notes. Actor-only conversation notes stay out of shared generation. Public notes come from a place the explorer has visited or currently occupies. The legacy-compatible memory-off flag retains the original proposal prompt for comparisons. Achievements are decided by host event keys and awarded once, with a maximum of two gold per achievement. A model label can suggest a private title, subject to length and character limits.
