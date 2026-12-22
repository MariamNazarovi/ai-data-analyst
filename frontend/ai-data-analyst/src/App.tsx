import { Navigate, createBrowserRouter, RouterProvider } from 'react-router-dom';
import { AppLayout } from './components/layout/AppLayout';
import { DatasetShell } from './components/layout/DatasetShell';
import { AnalysisPage } from './pages/AnalysisPage';
import { ChatPage } from './pages/ChatPage';
import { DashboardPage } from './pages/DashboardPage';
import { DatasetOverviewPage } from './pages/DatasetOverviewPage';
import { DatasetsPage } from './pages/DatasetsPage';
import { NotFoundPage } from './pages/NotFoundPage';
import { ReportPage } from './pages/ReportPage';

const router = createBrowserRouter([
  {
    path: '/',
    element: <AppLayout />,
    children: [
      { index: true, element: <Navigate to="/dashboard" replace /> },
      { path: 'dashboard', element: <DashboardPage /> },
      { path: 'datasets', element: <DatasetsPage /> },
      {
        path: 'datasets/:id',
        element: <DatasetShell />,
        children: [
          { index: true, element: <DatasetOverviewPage /> },
          { path: 'analysis', element: <AnalysisPage /> },
          { path: 'chat', element: <ChatPage /> },
          { path: 'report', element: <ReportPage /> },
        ],
      },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
]);

export function App() {
  return <RouterProvider router={router} />;
}
