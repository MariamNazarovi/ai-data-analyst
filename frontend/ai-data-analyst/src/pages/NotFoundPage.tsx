import { Link } from 'react-router-dom';
import { EmptyState } from '../components/ui/primitives';

export function NotFoundPage() {
  return (
    <div className="page">
      <div className="card">
        <EmptyState
          icon="search"
          title="Page not found"
          description="That address does not match anything here."
          action={<Link to="/dashboard">Back to the dashboard</Link>}
        />
      </div>
    </div>
  );
}
