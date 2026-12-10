function nextLibraryDraftId(kind, source) {
  var skill = kind === "skill";
  var domain = skill ? "skills.common" : String((source && source.Host) || state.host || "common").toLowerCase();
  var base = domain + ".new";
  if (source) {
    var parts = String(source.Id || "").toLowerCase().match(/[a-z][a-z0-9]*/g) || [];
    if (skill) {
      if (parts[0] !== "skills") parts.unshift("skills");
      if (parts.length === 1) parts.push("common");
    } else if (!parts.length || parts[0] === "core" || parts[0] === "skills") {
      parts.unshift(domain);
    }
    base = parts.join(".") + ".copy";
  }

  var taken = new Set();
  (state.skillLibraryBaselineItems || []).concat(state.toolLibraryBaselineItems || []).forEach(function (record) {
    taken.add(record.id);
  });
  (state.skills || []).concat(state.tools || []).forEach(function (item) {
    taken.add(String(item.Id || "").toLowerCase());
    taken.add(String(item._baseId || "").toLowerCase());
  });
  for (var number = 1; ; number++) {
    var suffix = number === 1 ? "" : String(number);
    var id = base + suffix;
    if (id.length > 128) id = domain + ".copy" + suffix;
    if (!taken.has(id)) return id;
  }
}

function renameLibraryDraft(item, id, baseline) {
  if (id === item.Id) return;
  var original = item._baseId && baseline.find(function (record) {
    return record.baseId === item._baseId;
  });
  var initial = original ? original.comparable : item;
  if (!initial.Name || initial.Name === initial.Id) item.Name = id;
  item.Id = id;
}
