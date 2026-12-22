import { useState } from 'react';
import { useOutletContext } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { api, keys } from '../api/endpoints';
import type { DatasetOutletContext } from '../components/layout/DatasetShell';
import { ChatThread } from '../components/chat/ChatThread';
import { SqlWorkbench } from '../components/chat/SqlWorkbench';
import { Icon } from '../components/ui/Icon';

type Mode = 'ask' | 'sql';

export function ChatPage() {
  const { dataset } = useOutletContext<DatasetOutletContext>();
  const [mode, setMode] = useState<Mode>('ask');
  const dashboard = useQuery({ queryKey: keys.dashboard, queryFn: api.dashboard, staleTime: 30_000 });

  return (
    <div className="stack" style={{ gap: 16 }}>
      <div className="row">
        <div className="segmented" role="tablist" aria-label="Mode">
          <button role="tab" aria-selected={mode === 'ask'} className={mode === 'ask' ? 'active' : ''} onClick={() => setMode('ask')}>
            <Icon name="message" size={14} /> Ask in plain language
          </button>
          <button role="tab" aria-selected={mode === 'sql'} className={mode === 'sql' ? 'active' : ''} onClick={() => setMode('sql')}>
            <Icon name="code" size={14} /> SQL
          </button>
        </div>
      </div>

      {mode === 'ask' ? (
        <ChatThread datasetId={dataset.id} />
      ) : (
        <SqlWorkbench datasetId={dataset.id} aiEnabled={dashboard.data?.aiEnabled ?? false} />
      )}
    </div>
  );
}
