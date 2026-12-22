import type { Analysis, Insight, QualityIssue, Recommendation, Trend } from '../../api/types';
import { formatPercent } from '../../lib/format';
import { Icon, type IconName } from '../ui/Icon';
import { Badge, Card, EmptyState } from '../ui/primitives';
import { SeverityBadge } from '../ui/StatusBadge';

function InsightItem({ icon, title, detail, meta }: { icon: IconName; title: string; detail: string; meta?: string }) {
  return (
    <div className="insight">
      <div className="insight-title">
        <Icon name={icon} style={{ marginTop: 2, flexShrink: 0, color: 'var(--accent-text)' }} />
        <span>{title}</span>
      </div>
      <p className="insight-detail">{detail}</p>
      {meta && <span className="small muted">{meta}</span>}
    </div>
  );
}

function priorityTone(priority: string): 'critical' | 'warning' | 'neutral' {
  if (priority === 'high') return 'critical';
  if (priority === 'medium') return 'warning';
  return 'neutral';
}

/** The four insight groups the brief asks for: key insights, data quality, trends, recommendations. */
export function AnalysisSections({ analysis }: { analysis: Analysis }) {
  return (
    <div className="grid grid-2">
      <Card title="Key insights" description={`${analysis.keyInsights.length} findings from the computed profile`}>
        <div className="stack">
          {analysis.keyInsights.map((insight: Insight, i) => (
            <InsightItem
              key={i}
              icon="lightbulb"
              title={insight.title}
              detail={insight.detail}
              meta={insight.relatedColumn ? `Column: ${insight.relatedColumn}` : undefined}
            />
          ))}
        </div>
      </Card>

      <div className="stack" style={{ gap: 16 }}>
        <Card title="Data quality">
          <div className="stack">
            {analysis.dataQuality.length === 0 ? (
              <p className="secondary">No data-quality findings.</p>
            ) : (
              analysis.dataQuality.slice(0, 5).map((finding, i) => (
                <InsightItem key={i} icon="alert" title={finding.title} detail={finding.detail} />
              ))
            )}
          </div>
        </Card>

        <Card title="Trends">
          <div className="stack">
            {analysis.trends.length === 0 ? (
              <p className="secondary">No date column was found, so there is no trend to describe.</p>
            ) : (
              analysis.trends.map((trend: Trend, i) => (
                <InsightItem key={i} icon="trending" title={trend.title} detail={trend.detail} meta={`Direction: ${trend.direction}`} />
              ))
            )}
          </div>
        </Card>
      </div>

      <Card title="Recommendations" className="grid-span-all">
        <div className="grid grid-3">
          {analysis.recommendations.map((recommendation: Recommendation, i) => (
            <div key={i} className="insight">
              <div className="row">
                <Badge tone={priorityTone(recommendation.priority)}>
                  <Icon name="alert" size={12} /> {recommendation.priority} priority
                </Badge>
              </div>
              <div className="insight-title">{recommendation.title}</div>
              <p className="insight-detail">{recommendation.detail}</p>
              {recommendation.expectedImpact && <span className="small muted">{recommendation.expectedImpact}</span>}
            </div>
          ))}
        </div>
      </Card>
    </div>
  );
}

/** Detected quality problems, each with its suggested fix. Nothing is applied automatically. */
export function QualityIssueList({ issues }: { issues: QualityIssue[] }) {
  if (issues.length === 0) {
    return (
      <EmptyState
        icon="checkCircle"
        title="No data quality issues detected"
        description="Checked for missing values, duplicates, type inconsistencies, inconsistent category spellings, constant columns and outliers."
      />
    );
  }

  return (
    <div>
      {issues.map((issue, i) => (
        <div key={`${issue.code}-${issue.columnName ?? ''}-${i}`} className="issue">
          <SeverityBadge severity={issue.severity} />
          <div>
            <strong>{issue.title}</strong>
            <p className="small secondary" style={{ marginTop: 2 }}>
              {issue.description}
            </p>
            <p className="issue-fix">
              <strong>Suggested fix:</strong> {issue.suggestedFix}
            </p>
            {issue.exampleValues.length > 0 && (
              <div className="issue-examples">
                {issue.exampleValues.map((value) => (
                  <span key={value} className="chip">
                    {value}
                  </span>
                ))}
              </div>
            )}
            {issue.affectedPercentage > 0 && (
              <span className="small muted">Affects {formatPercent(issue.affectedPercentage, 2)}</span>
            )}
          </div>
        </div>
      ))}
    </div>
  );
}
