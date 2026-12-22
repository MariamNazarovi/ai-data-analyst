import { useState } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { api, keys } from '../../api/endpoints';
import type { SqlResponse } from '../../api/types';
import { formatDuration } from '../../lib/format';
import { ResultTable } from '../data/ResultTable';
import { Icon } from '../ui/Icon';
import { Button, Callout, Card, Skeleton } from '../ui/primitives';
import { useToast } from '../ui/Toast';

/**
 * Natural-language SQL, with the four things the brief asks to show: the question, the SQL, the
 * result, and an explanation. The generated statement lands in an editor rather than running
 * blind, and a refused statement is shown with the rule that refused it.
 */
export function SqlWorkbench({ datasetId, aiEnabled }: { datasetId: string; aiEnabled: boolean }) {
  const toast = useToast();
  const [question, setQuestion] = useState('');
  const [sql, setSql] = useState('SELECT *\nFROM dataset\nLIMIT 20');
  const [response, setResponse] = useState<SqlResponse | null>(null);

  const schema = useQuery({ queryKey: keys.sqlSchema(datasetId), queryFn: () => api.getSqlSchema(datasetId) });

  const generate = useMutation({
    mutationFn: () => api.generateSql(datasetId, question),
    onSuccess: (result) => {
      setResponse(result);
      if (result.generatedSql) {
        setSql(result.generatedSql);
      }
    },
    onError: (error) => toast.error('Could not generate SQL', error.message),
  });

  const run = useMutation({
    mutationFn: () => api.runSql(datasetId, sql),
    onSuccess: (result) => setResponse(result),
    onError: (error) => toast.error('Could not run the query', error.message),
  });

  return (
    <div className="grid sql-layout">
      <div className="stack" style={{ gap: 16 }}>
        <Card title="Ask for SQL" description="Describe what you want; the query is generated, checked and shown before it runs.">
          {!aiEnabled && (
            <div style={{ marginBottom: 12 }}>
              <Callout tone="info">
                SQL generation needs a language model. You can still write and run queries below — they go through
                the same safety checks.
              </Callout>
            </div>
          )}
          <form
            className="row"
            onSubmit={(event) => {
              event.preventDefault();
              if (question.trim()) {
                generate.mutate();
              }
            }}
          >
            <input
              className="input"
              style={{ flex: 1 }}
              placeholder="e.g. Top 10 customers by total revenue"
              value={question}
              onChange={(event) => setQuestion(event.target.value)}
              disabled={!aiEnabled}
              aria-label="Question for SQL generation"
            />
            <Button type="submit" variant="primary" icon="sparkles" disabled={!aiEnabled || !question.trim()} loading={generate.isPending}>
              Generate
            </Button>
          </form>
        </Card>

        <Card
          title="Query"
          description="Read-only. Runs against an isolated copy of this dataset, never the application database."
          actions={
            <Button variant="primary" icon="play" size="sm" loading={run.isPending} disabled={!sql.trim()} onClick={() => run.mutate()}>
              Run
            </Button>
          }
        >
          <label htmlFor="sql-editor" className="sr-only">
            SQL query
          </label>
          <textarea
            id="sql-editor"
            className="textarea"
            style={{ fontFamily: 'var(--font-mono)', fontSize: 13, minHeight: 150 }}
            spellCheck={false}
            value={sql}
            onChange={(event) => setSql(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) {
                event.preventDefault();
                run.mutate();
              }
            }}
          />
          <span className="small muted">Ctrl + Enter to run</span>
        </Card>

        {response && (
          <Card
            title={response.isValid ? 'Result' : 'Query refused'}
            description={response.question ? `Question: ${response.question}` : undefined}
            actions={<span className="small muted">{formatDuration(response.durationMs)}</span>}
          >
            <div className="stack">
              {!response.isValid ? (
                <Callout tone="warning" icon="alert">
                  {response.validationError}
                </Callout>
              ) : (
                <>
                  {response.executedSql && response.executedSql !== response.generatedSql && (
                    <>
                      <span className="small secondary">Executed as (row limit applied):</span>
                      <pre className="code-block">{response.executedSql}</pre>
                    </>
                  )}
                  {response.result && (
                    <>
                      <ResultTable columns={response.result.columns} rows={response.result.rows} caption="Query result" />
                      <span className="small muted">
                        {response.result.rowCount} row{response.result.rowCount === 1 ? '' : 's'}
                        {response.result.truncated && ' — truncated at the row limit'}
                      </span>
                    </>
                  )}
                </>
              )}
              {response.explanation && (
                <div className="callout">
                  <Icon name="lightbulb" />
                  <div>
                    <strong>Explanation</strong>
                    <p style={{ marginTop: 2 }}>{response.explanation}</p>
                  </div>
                </div>
              )}
            </div>
          </Card>
        )}
      </div>

      <Card title="Schema" description={schema.data ? `Table "${schema.data.tableName}", ${schema.data.rowCount.toLocaleString()} rows` : undefined}>
        {!schema.data ? (
          <Skeleton height={200} />
        ) : (
          <div className="stack">
            <div className="stack" style={{ gap: 6 }}>
              {schema.data.columns.map((column) => (
                <button
                  key={column.sqlName}
                  className="row btn-ghost"
                  style={{ justifyContent: 'space-between', border: 'none', background: 'none', padding: '2px 0', cursor: 'pointer' }}
                  title={`Insert "${column.sqlName}"`}
                  onClick={() => setSql((current) => `${current}${current.endsWith(' ') || current.endsWith('\n') ? '' : ' '}"${column.sqlName}"`)}
                >
                  <code>{column.sqlName}</code>
                  <span className="small muted">{column.sqlType}</span>
                </button>
              ))}
            </div>
            <div>
              <h4 style={{ marginBottom: 6 }}>Safety rules</h4>
              <ul className="small secondary" style={{ margin: 0, paddingLeft: 18 }}>
                {schema.data.safetyRules.map((rule) => (
                  <li key={rule} style={{ marginBottom: 4 }}>
                    {rule}
                  </li>
                ))}
              </ul>
            </div>
          </div>
        )}
      </Card>
    </div>
  );
}
