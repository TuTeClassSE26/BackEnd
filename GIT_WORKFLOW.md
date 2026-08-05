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

## Workflow gợi ý

1. Checkout `main` (hoặc branch base của team) và pull mới nhất.
2. Tạo branch theo convention.
3. Commit theo format `[StudentID] type: ...`.
4. Push branch và mở Pull Request.
5. Review / merge theo quy trình nhóm.

```bash
git checkout main
git pull
git checkout -b feature/DE180995-login-page
# ... code ...
git add .
git commit -m "[DE180995] feat: add login page"
git push -u origin HEAD
```

