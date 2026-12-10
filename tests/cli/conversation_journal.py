"""Read conversation and resource journals produced by a Workspace CLI fixture."""
import json


MODEL_REQUEST = 1
MODEL_RESPONSE = 2


def segments(root):
    streams = list((root / "state/storage-v2/conversation-streams").glob("*/00000001.jsonl"))
    if len(streams) != 1:
        raise ValueError("Expected one Workspace conversation stream")
    return sorted(streams[0].parent.glob("*.jsonl"))


def records(paths):
    for path in paths:
        with path.open(encoding="utf-8") as stream:
            for line in stream:
                yield json.loads(line)


def resource_attempts(root):
    directory = root / "state/storage-v2/resource-authority/resource-stream"
    for row in records(sorted(directory.glob("*.jsonl"))):
        if row["Data"].get("Attempt"):
            yield row["Kind"], row["Data"]


def chat_commits(root):
    for row in records(segments(root)):
        if row["Kind"] == "chat.committed":
            yield row["Sequence"], row["Data"]
