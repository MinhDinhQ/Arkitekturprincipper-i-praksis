#!/usr/bin/env bash
# Opgave 6.1 - opsplitning af data på rækkeniveau.
# medium-datasættet indeholder kun én bruger (allen-p), så der splittes på
# mail-mapper i stedet for brugere. Hvert dokument havner i præcis én database.
#
#   shard A: _sent_mail, all_documents, contacts, deleted_items, discussion_threads
#   shard B: inbox, notes_inbox, sent, sent_items, straw
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SEDATA="${SEDATA:-$HOME/Desktop/seData copy}"
USER_DIR="$SEDATA/medium/allen-p"

dotnet run --project "$ROOT/indexer" -- "$ROOT/Data/searchDB-shardA.db" \
  "$USER_DIR/_sent_mail" "$USER_DIR/all_documents" "$USER_DIR/contacts" \
  "$USER_DIR/deleted_items" "$USER_DIR/discussion_threads"

dotnet run --project "$ROOT/indexer" -- "$ROOT/Data/searchDB-shardB.db" \
  "$USER_DIR/inbox" "$USER_DIR/notes_inbox" "$USER_DIR/sent" \
  "$USER_DIR/sent_items" "$USER_DIR/straw"
