### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
PANALYZERS001 | PAnalyzers | Error | Name ambiguous arguments
PANALYZERS002 | PAnalyzers | Error | Read current UTC time through TimeProvider
PANALYZERS003 | PAnalyzers | Error | Avoid cancellation token sentinels
PANALYZERS004 | PAnalyzers | Error | Use declared cancellation tokens
PANALYZERS005 | PAnalyzers | Error | Forward available cancellation tokens
PANALYZERS006 | PAnalyzers | Error | Forward tokens traceable to the caller or a framework entry point
PANALYZERS007 | PAnalyzers | Error | Avoid blocking on asynchronous operations
PANALYZERS008 | PAnalyzers | Error | Avoid async void methods and callbacks
PANALYZERS009 | PAnalyzers | Error | Declare and register the configuration options validator in the expected layer
PANALYZERS010 | PAnalyzers | Error | Register configuration options and call `ValidateOnStart()` on every `AddOptions<T>()` chain, including named registrations in other projects
PANALYZERS011 | PAnalyzers | Error | Declare configuration options in a dedicated Options subdirectory
PANALYZERS012 | PAnalyzers | Error | Check the input to `!` through all casts, including user-defined conversions, for null values and potentially null defaults
PANALYZERS013 | PAnalyzers | Error | Declare an xUnit display name
PANALYZERS014 | PAnalyzers | Error | Describe the test condition
PANALYZERS015 | PAnalyzers | Error | Name the xUnit test by behavior and condition
PANALYZERS016 | PAnalyzers | Error | Separate the final assertion section
PANALYZERS017 | PAnalyzers | Error | Declare CancellationToken parameters last
PANALYZERS018 | PAnalyzers | Error | Write CancellationToken arguments last
PANALYZERS019 | PAnalyzers | Error | Order members by kind, accessibility, static and readonly modifiers
