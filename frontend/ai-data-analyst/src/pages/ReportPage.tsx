import { useState } from 'react';
import { useOutletContext } from 'react-router-dom';
import { useMutation } from '@tanstack/react-query';
import { API_BASE_URL } from '../api/client';
import { api } from '../api/endpoints';
import type { Report } from '../api/types';
import type { DatasetOutletContext } from '../components/layout/DatasetShell';
import { formatBytes, formatDate } from '../lib/format';
import { Button, Callout, Card } from '../components/ui/primitives';
import { Icon } from '../components/ui/Icon';
import { useToast } from '../components/ui/Toast';

const SECTIONS = [
  ['Dataset overview', 'Size, column composition, missing cells, duplicates and the overall quality score.'],
  ['Executive summary', 'A short narrative of what the dataset contains and what matters most.'],
  ['Data quality', 'Every detected issue with how much of the data it affects and a suggested fix.'],
  ['Column statistics', 'Min, quartiles, median, mean and max for numeric columns; top values for categorical ones.'],
  ['Visualisations', 'The most informative charts, drawn from the same data the dashboard uses.'],
  ['Correlations', 'The strongest pairwise relationships, with the causation caveat.'],
  ['Outliers', 'IQR and z-score results per numeric column, with the most extreme values.'],
  ['Key insights & trends', 'Findings grounded in the computed statistics.'],
  ['Recommendations', 'Prioritised next steps.'],
] as const;

export function ReportPage() {
  const { dataset } = useOutletContext<DatasetOutletContext>();
  const toast = useToast();
  const [includeAiInsights, setIncludeAiInsights] = useState(true);
  const [includeCharts, setIncludeCharts] = useState(true);
  const [report, setReport] = useState<Report | null>(null);

  const generate = useMutation({
    mutationFn: () => api.generateReport(dataset.id, includeAiInsights, includeCharts),
    onSuccess: (result) => {
      setReport(result);
      toast.success('Report ready', `${result.fileName} (${formatBytes(result.sizeBytes)})`);
    },
    onError: (error) => toast.error('Report generation failed', error.message),
  });

  const downloadUrl = `${API_BASE_URL}${api.reportDownloadUrl(dataset.id)}`;

  return (
    <div className="grid grid-2" style={{ alignItems: 'start' }}>
      <Card title="Generate a PDF report" description="A complete, shareable write-up of this dataset.">
        <div className="stack">
          <label className="checkbox">
            <input type="checkbox" checked={includeAiInsights} onChange={(event) => setIncludeAiInsights(event.target.checked)} />
            Include the narrative analysis (runs one if none exists)
          </label>
          <label className="checkbox">
            <input type="checkbox" checked={includeCharts} onChange={(event) => setIncludeCharts(event.target.checked)} />
            Include visualisations
          </label>

          <div className="row" style={{ marginTop: 8 }}>
            <Button variant="primary" icon="file" loading={generate.isPending} onClick={() => generate.mutate()}>
              Generate report
            </Button>
            {report && (
              <a className="btn" href={downloadUrl} download={report.fileName}>
                <Icon name="download" /> Download PDF
              </a>
            )}
          </div>

          {report && (
            <Callout tone="info" icon="checkCircle">
              <strong>{report.fileName}</strong> · {formatBytes(report.sizeBytes)} · generated {formatDate(report.generatedAt)}
            </Callout>
          )}

          <p className="small muted">
            Figures in the report are computed from every row of the dataset. Narrative sections state whether a
            language model or the built-in generator wrote them.
          </p>
        </div>
      </Card>

      <Card title="What the report contains">
        <div>
          {SECTIONS.map(([title, description], index) => (
            <div key={title} className="report-section">
              <span className="report-section-number">{index + 1}</span>
              <div>
                <strong>{title}</strong>
                <p className="small secondary">{description}</p>
              </div>
            </div>
          ))}
        </div>
      </Card>
    </div>
  );
}
