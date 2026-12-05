# Performance guidelines

Measure cold startup on release builds, cached navigation, dashboard loading, product search, local saves and animation smoothness on representative Android devices. The acceptance targets are 3 seconds, 300 ms, 2 seconds, 500 ms, 300 ms and 60 FPS respectively. API P95 is below 500 ms and crash-free sessions are above 99.5% for the agreed workload.

Use bounded queries, read projections, branch and tenant indexes, and EF Core no-tracking reads. Cache API state by account and organization and pass cancellation signals to mobile requests. Profile PostgreSQL query plans with realistic data and use Android profiling tools to measure device behavior before claiming target attainment.
