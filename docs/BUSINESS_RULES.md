# Business rules

- Remaining colli is `original + additional - completed`, never negative.
- A new progress entry cannot make completed colli exceed the workload total.
- Required labour is remaining colli divided by average productivity.
- Employee requirement rounds labour capacity up to the next whole employee.
- Missing productivity uses a clearly reported 100 colli/hour assumption.
- Transfers require qualification and manager approval.
- Approved transfers update the employee department in a transaction.
