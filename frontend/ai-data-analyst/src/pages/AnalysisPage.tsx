import { useOutletContext } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '../api/client';
import { api, keys } from '../api/endpoints';
import type { Analysis } from '../api/types';
import type { DatasetOutletContext } from '../components/layout/DatasetShell';
import { formatDuration, formatNumber, formatPercent, formatRelative } from '../lib/format';
import { ChartCard } from '../components/charts/ChartCard';
import { AnalysisSections, QualityIssueList } from '../components/insights/InsightViews';
import { Button, Callout, Card, EmptyState, ErrorState, Skeleton } from '../components/ui/primitives';
import { GeneratorBadge } from '../components/ui/StatusBadge';
import { useToast } from '../components/ui/Toast';

/** A dataset that has never been analysed returns 404; that is a state, not an error. */
async function fetchAnalysis(id: string): Promise<Analysis | null> {
  try {
    return await api.getAnalysis(id);
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) {
      return null;
    }

    throw error;
  }
}

export function AnalysisPage() {
  const { dataset } = useOutletContext<DatasetOutletContext>();
  const id = dataset.id;
  const queryClient = useQueryClient();
  const toast = useToast();

  const analysis = useQuery({ queryKey: keys.analysis(id), queryFn: () => fetchAnalysis(id) });
  const charts = useQuery({ queryKey: keys.charts(id), queryFn: () => api.getCharts(id) });
  const profile = useQuery({ queryKey: keys.profile(id), queryFn: () => api.getProfile(id) });
  const correlations = useQuery({ queryKey: keys.correlations(id), queryFn: () => api.getCorrelations(id) });
  const outliers = useQuery({ queryKey: keys.outliers(id), queryFn: () => api.getOutliers(id) });

  const analyse = useMutation({
    mutationFn: (forceRefresh: boolean) => api.analyse(id, forceRefresh),
    onSuccess: (result) => {
      queryClient.setQueryData(keys.analysis(id), result);
      void queryClient.invalidateQueries({ queryKey: keys.dashboard });
      toast.success(
        'Analysis ready',
        result.generatedBy === 'LanguageModel' ? `Written by ${result.model ?? 'the model'}.` : 'Produced by the statistical generator.',
      );
    },
    onError: (error) => toast.error('Analysis failed', error.message),
  });

  return (
    <div className="stack" style={{ gap: 24 }}>
      <Card
        title="AI analysis"
        description="Every figure below is computed from the full dataset. The model writes about those numbers — it does not produce them."
        actions={
          analysis.data ? (
            <Button icon="refresh" size="sm" loading={analyse.isPending} onClick={() => analyse.mutate(true)}>
              Regenerate
            </Button>
          ) : undefined
        }
      >
        {analysis.isError ? (
          <ErrorState error={analysis.error} onRetry={() => analysis.refetch()} />
        ) : analysis.isLoading ? (
          <Skeleton height={80} />
        ) : !analysis.data ? (
          <EmptyState
            icon="sparkles"
            title="No analysis yet"
            description="Generate an executive summary, key insights, data-quality findings, trends and recommendations for this dataset."
            action={
              <Button variant="primary" icon="sparkles" loading={analyse.isPending} onClick={() => analyse.mutate(false)}>
                Analyse dataset
              </Button>
            }
          />
        ) : (
          <div className="stack">
            <div className="row small secondary">
              <GeneratorBadge generatedBy={analysis.data.generatedBy} model={analysis.data.model} />
              <span>
                Generated {formatRelative(analysis.data.createdAt)} in {formatDuration(analysis.data.durationMs)}
              </span>
            </div>
            <p style={{ fontSize: 15, lineHeight: 1.6 }}>{analysis.data.executiveSummary}</p>
            {analysis.data.fallbackReason && <Callout tone="warning">{analysis.data.fallbackReason}</Callout>}
          </div>
        )}
      </Card>

      {analysis.data && <AnalysisSections analysis={analysis.data} />}

      <section className="stack">
        <h2>Visualisations</h2>
        {charts.isError ? (
          <div className="card">
            <ErrorState error={charts.error} onRetry={() => charts.refetch()} />
          </div>
        ) : !charts.data ? (
          <div className="grid grid-2">
            <Skeleton height={340} style={{ borderRadius: 14 }} />
            <Skeleton height={340} style={{ borderRadius: 14 }} />
          </div>
        ) : charts.data.length === 0 ? (
          <div className="card">
            <EmptyState icon="chart" title="Nothing to chart" description="This dataset has no numeric, categorical or date columns to visualise." />
          </div>
        ) : (
          <div className="grid grid-2">
            {charts.data.map((chart) => (
              <ChartCard key={chart.id} chart={chart} />
            ))}
          </div>
        )}
      </section>

      <div className="grid grid-2">
        <Card title="Data quality issues" description="Suggestions only — the uploaded file is never modified.">
          {profile.data ? <QualityIssueList issues={profile.data.qualityIssues} /> : <Skeleton height={160} />}
        </Card>

        <Card title="Strongest correlations" description={correlations.data?.caveat}>
          {!correlations.data ? (
            <Skeleton height={160} />
          ) : correlations.data.strongestPositive.length + correlations.data.strongestNegative.length === 0 ? (
            <EmptyState icon="chart" title="No correlations" description="Correlations need at least two numeric columns." />
          ) : (
            <div className="table-wrap">
              <table className="table">
                <thead>
                  <tr>
                    <th scope="col">Columns</th>
                    <th scope="col" className="num">r</th>
                    <th scope="col">Strength</th>
                    <th scope="col" className="num">Rows</th>
                  </tr>
                </thead>
                <tbody>
                  {[...correlations.data.strongestPositive, ...correlations.data.strongestNegative].map((pair) => (
                    <tr key={`${pair.columnA}-${pair.columnB}`}>
                      <td>
                        {pair.columnA} × {pair.columnB}
                      </td>
                      <td className="num">{pair.coefficient.toFixed(3)}</td>
                      <td className="secondary">
                        {pair.strength} {pair.direction}
                      </td>
                      <td className="num">{pair.sampleSize.toLocaleString()}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      </div>

      <Card title="Outliers" description={outliers.data?.methodNote}>
        {!outliers.data ? (
          <Skeleton height={160} />
        ) : outliers.data.columns.length === 0 ? (
          <EmptyState icon="chart" title="No numeric columns" description="Outlier detection runs on numeric columns." />
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Column</th>
                  <th scope="col" className="num">IQR outliers</th>
                  <th scope="col" className="num">Z-score outliers</th>
                  <th scope="col">Fences (1.5 × IQR)</th>
                  <th scope="col">Most extreme values</th>
                </tr>
              </thead>
              <tbody>
                {outliers.data.columns.map((column) => (
                  <tr key={column.columnName}>
                    <td>
                      <strong>{column.columnName}</strong>
                    </td>
                    <td className="num">
                      {column.iqrOutlierCount.toLocaleString()} ({formatPercent(column.iqrOutlierPercentage, 2)})
                    </td>
                    <td className="num">
                      {column.zScoreOutlierCount.toLocaleString()} ({formatPercent(column.zScoreOutlierPercentage, 2)})
                    </td>
                    <td className="secondary">
                      {formatNumber(column.lowerFence)} to {formatNumber(column.upperFence)}
                    </td>
                    <td>
                      <div className="issue-examples" style={{ marginTop: 0 }}>
                        {column.exampleValues.length === 0 ? (
                          <span className="muted">None</span>
                        ) : (
                          column.exampleValues.slice(0, 4).map((value, i) => (
                            <span key={i} className="chip">
                              {formatNumber(value)}
                            </span>
                          ))
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </div>
  );
}
