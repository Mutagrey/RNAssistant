"""Read the single Workspace journal produced by a CLI fixture."""
import json


MODEL_REQUEST = 1
MODEL_RESPONSE = 2


def segments(root):
    streams = list((root / "state/storage-v2/conversation-streams").glob("*/00000001.jsonl"))
    if len(streams) != 1:
        raise ValueError("Expected one Workspace conversation stream")
    return sorted(streams[0].parent.glob("*.jsonl"))


def chat_commits(root):
    for path in segments(root):
        for line in path.read_text(encoding="utf-8").splitlines():
            row = json.loads(line)
            if row["Kind"] == "chat.committed":
                yield row["Sequence"], row["Data"]
