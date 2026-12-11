# Naming conventions

- Use business terms and descriptive names for types, methods, parameters, variables, properties, and database columns. Avoid vague names, unnecessary abbreviations, and single-letter names.
- Follow standard C# and TypeScript casing. Keep familiar framework names such as `Id` and `DbContext`.
- Include units or time standards where they clarify a value, as in `MaximumRoomBookingDurationInMinutes` and `StartTimeUtc`.
- Name Boolean values as predicates, using `Is`, `Has`, `Can`, or `Requires` where appropriate.
- Use the same business terms in domain models, database columns, API contracts, and frontend code. When renaming an established field, update its references and account for existing consumers and persisted data.
- Prefer straightforward code and concise names whose meaning is clear in context.
