# Git Workflow Convention

Quy định làm việc Git cho nhóm TuteClass Backend.

## Branch Naming Convention

| Loại | Pattern |
|---|---|
| Feature | `feature/studentid-task-name` |
| Bugfix | `bugfix/studentid-error-name` |
| Docs | `docs/studentid-update-audit-log` |
| Test | `test/studentid-test-case-name` |

**Rules**

- Dùng **Student ID** (vd. `DE180995`), không dùng tên.
- `task-name` / `error-name`: chữ thường, cách bằng dấu `-`, ngắn gọn.
- Một branch = một task rõ ràng.

**Examples**

```text
feature/DE180995-login-page
bugfix/DE180995-login-validation
docs/DE180995-update-TECH_STACK.md
test/DE180995-login-test-case
```

## Commit Message Convention

```text
[StudentID] type: short description
```

| Type | Khi nào dùng |
|---|---|
| `feat` | Thêm tính năng mới |
| `fix` | Sửa bug |
| `docs` | Cập nhật tài liệu |
| `test` | Thêm / sửa test |
| `refactor` | Refactor, không đổi behavior |
| `chore` | Tooling, config, cleanup |

**Examples**

```text
[DE180995] feat: add login page
[DE180995] fix: fix login validation
[DE180995] docs: update AI audit log
[DE180995] test: add login test case
```
