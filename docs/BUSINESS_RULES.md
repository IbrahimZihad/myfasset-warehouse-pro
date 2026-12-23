# Business rules

- Remaining colli is `original + additional - completed`, never negative.
- A new progress entry cannot make completed colli exceed the workload total.
- Required labour is remaining colli divided by average productivity.
- Employee requirement rounds labour capacity up to the next whole employee.
- Missing productivity uses a clearly reported 100 colli/hour assumption.
- Transfers require qualification and manager approval.
- Approved transfers update the employee department in a transaction.
- Daily staffing forecasts use employees with an approved qualification who are scheduled in the workload department and marked present.
- Remaining productive shift time excludes time before shift start, time after shift end, and any unconsumed break minutes.
- Forecast overtime is reported as additional employee-hours beyond scheduled productive capacity; it is an estimate based on measured or assumed colli/hour productivity.
