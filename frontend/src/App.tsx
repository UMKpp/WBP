import { Route, Routes } from 'react-router'

export function App() {
  return (
    <Routes>
      <Route
        path="/"
        element={
          <main className="container py-5">
            <h1>Workspace Booking Platform</h1>
          </main>
        }
      />
    </Routes>
  )
}
