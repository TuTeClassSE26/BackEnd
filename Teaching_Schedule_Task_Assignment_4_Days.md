# Teaching Schedule — Task Assignment Plan (4 Days)

## 1. Team Roles

- **Vy**: Main developer, responsible for both Frontend and Backend.
- **Huân**: Main developer, responsible for both Frontend and Backend.
- **Huy**: Backend-only support, responsible for approximately **25–30% of the Backend workload**.
- Huy does not own Frontend tasks and does not take a separate heavy QA/testing workload.

---

## 2. Overall Task Tree

```text
TEACHING SCHEDULE
│
├── 1. SHARED CONTRACT
│   │
│   ├── Vy
│   ├── Huân
│   └── Huy
│
│   Chốt:
│   ├── SchedulePattern DTO
│   ├── ClassSession DTO
│   ├── Calendar DTO
│   ├── Create Schedule Request
│   ├── Update Session Request
│   ├── Update Pattern Request
│   └── Cancel Session Request
│
├── 2. CALENDAR + CREATE SCHEDULE
│   │
│   └── OWNER: VY
│       │
│       ├── FE
│       │   ├── ScheduleCalendar.tsx
│       │   ├── CalendarToolbar.tsx
│       │   ├── calendarUtils.ts
│       │   ├── CreateSchedulePanel.tsx
│       │   └── ScheduleForm.tsx
│       │
│       └── BE
│           ├── Calendar Query
│           ├── Create Non-recurring
│           ├── Create Recurring
│           └── Generate ClassSession orchestration
│
├── 3. SESSION DETAIL + EDIT
│   │
│   └── OWNER: HUÂN
│       │
│       ├── FE
│       │   ├── Session Detail Panel
│       │   ├── EditSessionPanel.tsx
│       │   ├── Edit Scope
│       │   └── EditRecurringSchedulePanel.tsx
│       │
│       └── BE
│           ├── Get Session Detail
│           ├── Update Single Session
│           └── Update SchedulePattern
│
├── 4. CANCEL + VALIDATION + RECONCILE SUPPORT
│   │
│   └── OWNER BE: HUY
│       │
│       ├── Schedule Validation Service
│       │   ├── StartTime / EndTime
│       │   ├── Session Duration
│       │   ├── Teacher Time Window
│       │   ├── Repeat count
│       │   └── Repeat until date
│       │
│       ├── Cancel Session BE
│       │   ├── Cancel command
│       │   ├── Reason validation
│       │   └── Status → Cancelled
│       │
│       ├── Pattern generation helper
│       │   ├── Generate dates
│       │   ├── DaysOfWeek matching
│       │   └── End-condition calculation
│       │
│       └── Reconcile helper
│           ├── Classify protected sessions
│           ├── Determine sessions to create
│           └── Determine sessions to cancel
│
└── 5. INTEGRATION
    │
    ├── VY
    │   └── Calendar + Create
    │
    ├── HUÂN
    │   └── Detail + Edit + Recurring + Cancel FE
    │
    └── HUY
        └── BE support / bug fix
```

---

## 3. Backend Workload Distribution

```text
TỔNG BACKEND SCHEDULE
│
├── VY                         ~35–40%
│   ├── Calendar Query
│   ├── Create Non-recurring
│   ├── Create Recurring orchestration
│   └── Create integration
│
├── HUÂN                       ~32–37%
│   ├── Session Detail
│   ├── Update Single Session
│   ├── Update Pattern orchestration
│   └── Recurring Edit
│
└── HUY                        ~25–30%
    ├── Validation Service
    ├── Cancel Session
    ├── Pattern generation helper
    └── Reconcile helper
```

---

## 4. Dependency Tree

```text
                     API CONTRACT
                          │
              ┌───────────┼───────────┐
              │           │           │
              ▼           ▼           ▼
             VY          HUÂN        HUY
              │           │           │
       Calendar/Create    Edit    Shared BE Logic
              │           │           │
              │           │      ┌────┴─────┐
              │           │      │          │
              │           │ Validation   Helpers
              │           │      │          │
              │           └──────┼──────────┘
              │                  │
              └──────────────────┤
                                 ▼
                           Integration
```

### Dependency principle

Huy should provide reusable Backend helpers, but Huy should **not become a blocker** for Vy or Huân.

```text
Vy - CreateRecurring
        │
        ├── uses PatternGenerator from Huy
        │
        └── can mock/interface first if helper is not finished

Huân - UpdatePattern
        │
        ├── uses ReconcileHelper from Huy
        │
        └── can continue FE/API orchestration independently
```

---

# 5. Day 1 — Contract + Skeleton

## Vy

```text
VY
│
├── Chốt Create + Calendar DTO
├── FE Calendar skeleton
│   ├── Day
│   ├── Week
│   └── Month
├── Slot selection
└── BE Calendar Query
```

## Huân

```text
HUÂN
│
├── Chốt Edit DTO
├── Session Detail FE
├── Edit Scope UI
└── Get Session Detail BE
```

## Huy

```text
HUY
│
├── ScheduleValidationService
│   ├── EndTime > StartTime
│   ├── Session Duration
│   ├── Teacher Time Window
│   ├── Repeat count
│   └── Repeat until date
│
└── PatternGenerator skeleton
```

### End of Day 1

```text
API Contract Frozen
        ↓
Vy / Huân / Huy can continue coding independently
```

---

# 6. Day 2 — Create + Edit Single Session

## Vy — Create Schedule

```text
VY
│
├── CreateSchedulePanel
├── ScheduleForm
├── Non-repeat UI
├── Repeat UI
├── Create Non-recurring BE
└── Create Recurring orchestration BE
```

## Huân — Edit Single Session

```text
HUÂN
│
├── EditSessionPanel
├── PATCH ClassSession
├── Date / Time
├── Location
├── Meeting URL
└── FE ↔ BE Integration
```

## Huy — Pattern Generator

```text
HUY
│
├── PatternGenerator
│
├── Input
│   ├── DaysOfWeek
│   ├── StartDate
│   ├── StartTime
│   ├── RepeatCount
│   └── UntilDate
│
└── Output
    └── List of session dates that need to be created
```

---

# 7. Day 3 — Recurring Edit + Cancel + Integration

## Vy

```text
VY
│
├── Hoàn thiện Create integration
├── Calendar rendering
│   ├── Scheduled
│   ├── Cancelled
│   └── Completed
├── Recurring indicator
└── Fix Create bugs
```

## Huân

```text
HUÂN
│
├── EditRecurringSchedulePanel
├── PUT SchedulePattern
├── Update Pattern orchestration
└── Integrate ReconcileHelper from Huy
```

## Huy

```text
HUY
│
├── CancelSession BE
│   ├── Cancel command
│   ├── Reason validation
│   └── Status → Cancelled
│
└── ReconcileHelper
    │
    ├── Input
    │   ├── Old Pattern
    │   ├── New Pattern
    │   └── Existing Sessions
    │
    └── Output
        ├── Keep
        ├── Create
        └── Cancel
```

### Reconcile Rules

```text
Completed
    → KEEP

Cancelled
    → KEEP

Session has attendance
    → KEEP

Session has lesson/document data
    → KEEP

Future Scheduled session still matches pattern
    → KEEP

Future Scheduled session no longer matches pattern
    → CANCEL

New session required by updated pattern
    → CREATE
```

---

# 8. Day 4 — Integration + Bug Fix

No new feature should be started on Day 4.

## Vy

```text
VY
│
├── Create full flow
├── Calendar full flow
├── Loading / Error states
└── Bug fixing
```

## Huân

```text
HUÂN
│
├── Edit Single Session flow
├── Edit Recurring flow
├── Cancel FE integration
└── Bug fixing
```

## Huy

```text
HUY
│
├── Fix Validation
├── Fix PatternGenerator
├── Fix ReconcileHelper
├── Fix Cancel Session BE
└── Support BE integration bugs
```

---

# 9. Communication Between Members

```text
VY ←────────────────→ HUÂN
│                      │
│ API contract         │
│ Calendar event DTO   │
│ Refresh strategy     │
│                      │
└───────┐        ┌─────┘
        ▼        ▼
           HUY
       Shared BE Logic
```

## Vy ↔ Huy

```text
CreateRecurring
      ↓
PatternGenerator

Create validation
      ↓
ScheduleValidationService
```

## Huân ↔ Huy

```text
EditRecurring
      ↓
ReconcileHelper

Cancel FE
      ↓
CancelSession API
```

## Vy ↔ Huân

```text
Calendar
   ↓
Click Session
   ↓
Session Detail

Edit / Cancel Success
   ↓
Refetch Calendar
```

---

# 10. Final Task Assignment

| Task | Main | Support | Day |
|---|---|---|---|
| API Contract + DTO | Vy + Huân | Huy | Day 1 |
| Calendar Query BE | Vy | Huy if needed | Day 1 |
| Schedule Calendar FE | Vy | — | Day 1 |
| Create Schedule FE | Vy | — | Day 1–2 |
| Create Non-recurring BE | Vy | — | Day 2 |
| Create Recurring BE orchestration | Vy | Huy | Day 2 |
| Session Detail FE/BE | Huân | — | Day 1–2 |
| Edit Single Session FE/BE | Huân | — | Day 2 |
| Schedule Validation BE | Huy | — | Day 1–2 |
| Pattern Generator BE | Huy | Vy | Day 2 |
| Edit Recurring FE | Huân | — | Day 3 |
| Update Pattern BE orchestration | Huân | Huy | Day 3 |
| Reconcile Helper BE | Huy | Huân | Day 3 |
| Cancel Session BE | Huy | Huân | Day 3 |
| Cancel Session FE | Huân | — | Day 3 |
| Create Integration | Vy | Huy | Day 3–4 |
| Edit Integration | Huân | Huy | Day 3–4 |
| Bug Fix / Integration Support | Vy + Huân | Huy | Day 4 |

---

# 11. Ownership Summary

```text
VY
├── FE: Calendar
├── FE: Create Schedule
├── BE: Calendar Query
├── BE: Create Non-recurring
└── BE: Create Recurring orchestration

HUÂN
├── FE: Session Detail
├── FE: Edit Single Session
├── FE: Edit Recurring
├── FE: Cancel Session
├── BE: Session Detail
├── BE: Update Single Session
└── BE: Update Pattern orchestration

HUY
├── BE: Schedule Validation Service
├── BE: Pattern Generator
├── BE: Reconcile Helper
├── BE: Cancel Session
└── BE: Integration / bug support
```

---

## 12. Working Rule

```text
Vy + Huân
    = Feature Owners
    = FE + BE end-to-end

Huy
    = Backend-only
    = ~25–30% BE workload
    = Shared logic + supporting endpoints

Goal:
    Avoid blocking
        ↓
    Parallel development
        ↓
    Integration on Day 3
        ↓
    Day 4 reserved for stabilization
```
