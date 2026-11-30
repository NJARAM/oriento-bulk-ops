import { Link } from 'react-router'

export default function NotFoundPage() {
  return (
    <div className="card">
      <h2>Page not found</h2>
      <p className="sub">That address is not part of the console.</p>
      <Link to="/">Back to the dashboard</Link>
    </div>
  )
}
