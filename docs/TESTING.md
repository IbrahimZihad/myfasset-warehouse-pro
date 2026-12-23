# Testing

The xUnit suite verifies:

- Basic 2,000-colli / 100-colli-hour four-employee calculation
- Additional and completed colli
- Combined employee capacity
- Deadline risk
- Missing productivity assumptions
- Forecasts with future shift starts and overtime capacity
- Attendance/scheduling qualification rules
- Transfer approval updates employee and current shift department

Run the suite with `dotnet test tests/WarehousePro.Tests/WarehousePro.Tests.csproj`.
