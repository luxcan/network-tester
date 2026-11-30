---
id: NN-slug
title: <Human title>
status: draft            # draft | ready | in-progress | done
depends_on: [NN-slug]    # PRP ids that must be done first
milestone: v1            # v1 | v2 | backlog
confidence: N/10         # one-pass implementation confidence
---

# PRP NN — <Title>

## 1. Goal

One paragraph. What exists at the end of this PRP that did not exist before. Written so
someone can tell, by looking at the repo, whether it is done.

**Definition of done**
- [ ] Concrete, checkable outcome
- [ ] Concrete, checkable outcome

## 2. Why

- Business/user value in one or two bullets.
- What this unblocks (name the downstream PRPs).
- Where it sits in the design handoff (screen id, README section).

## 3. Scope

**In scope**
- ...

**Explicitly out of scope** (and which PRP owns it instead)
- ...

## 4. Context

> Everything the implementing agent needs. Assume it has read `CLAUDE.md` and nothing else.

### Design references
| What | Where |
| --- | --- |
| Screen spec | `design/README.md` § `<section>` |
| Screenshot | `design/screenshots/<file>.png` |
| HTML reference | `design/Resource Planner.dc.html` lines `N–M` |
| Extracted spec | `PRPs/ai_docs/<file>.md` |

### Existing code to read first
| File | Why |
| --- | --- |
| ... | ... |

### Library / API notes
- Package + version, and the specific API being used.
- Link to docs where non-obvious.

### Known gotchas
```
# CRITICAL: <the thing that will silently break>
```

## 5. Implementation blueprint

### Data model / contracts
```csharp
// exact signatures, not prose
```

### Task list — in order
1. **CREATE** `path/to/File.cs` — ...
2. **MODIFY** `path/to/Other.cs` — find `<anchor>`, add ...
3. ...

### Pseudocode for the non-obvious parts
```csharp
// only where the approach matters; skip for boilerplate
```

### Integration points
| Concern | Change |
| --- | --- |
| DI registration | `App.xaml.cs` → `services.AddSingleton<...>()` |
| Migrations | `dotnet ef migrations add <Name> -p src/ProjectPlanner.Data -s src/ProjectPlanner.App` |
| Resources | merge `Resources/<X>.xaml` into `App.xaml` |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build ProjectPlanner.sln -warnaserror
dotnet format ProjectPlanner.sln --verify-no-changes
```

### Level 2 — unit tests
Cases this PRP must add:
| Test | Asserts |
| --- | --- |
| `Method_Condition_Expectation` | ... |

```bash
dotnet test tests/<Project>/<Project>.csproj
```

### Level 3 — run it
```bash
dotnet run --project src/ProjectPlanner.App
```
Manual checks:
- [ ] observable behaviour matching the screenshot
- [ ] ...

## 7. Anti-patterns

- ❌ Don't hard-code weekends or holidays — go through `IWorkingCalendar`.
- ❌ Don't put a hex literal in a view — use a token from `Resources/Tokens.xaml`.
- ❌ Don't add business logic to code-behind.
- ❌ Don't ship placeholder design data as seed data without marking it as such.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | ... | no | ... |
