import { useId, useState } from 'react';
import { getAxisTicks } from '../lib/chart';
import { getAdminStyles, type Theme } from '../lib/theme';

// Charts for the admin Insights tab, drawn with plain HTML.

interface ColumnChartProps {
  theme: Theme;
  title: string;
  note: string;
  /** In drawing order. With `stacked`, the first is at the bottom. */
  series: { name: string; color: string }[];
  /** One group of columns per point, with a value for each series. */
  points: { label: string; values: number[] }[];
  /** Stack the series and show their total, instead of placing them side by side. */
  stacked?: boolean;
  format?: (value: number) => string;
}

// With more points than this, only every second label fits on a phone.
const MAX_LABELS = 7;

const sum = (values: number[]) => values.reduce((total, value) => total + value, 0);

/**
 * Column chart. The legend doubles as the readout: it shows the values of the column under the
 * pointer, or of the last one. "Table" shows every value, also for keyboards and screen readers.
 */
export function ColumnChart({
  theme,
  title,
  note,
  series,
  points,
  stacked = false,
  format = (value) => value.toLocaleString('en-IN'),
}: ColumnChartProps) {
  const { panel, mutedText, button, divide } = getAdminStyles(theme);
  const headingId = useId();
  const [selected, setSelected] = useState(points.length - 1);
  const [showTable, setShowTable] = useState(false);

  const ticks = getAxisTicks(
    Math.max(...points.map(({ values }) => (stacked ? sum(values) : Math.max(...values))))
  );
  const top = ticks[ticks.length - 1];
  // The period can change to fewer columns while one is selected; then show the last one.
  const active = Math.min(selected, points.length - 1);
  const current = points[active];
  const gridColor = theme === 'light' ? 'border-[#E7E3F6]' : 'border-white/[0.08]';

  return (
    <section
      aria-labelledby={headingId}
      className={`min-w-0 rounded-[14px] border p-4 sm:p-5 ${panel}`}
    >
      <div className="flex items-start justify-between gap-3">
        <div>
          <h2 id={headingId} className="text-[15px] font-bold">
            {title}
          </h2>
          <p className={`text-[12px] ${mutedText}`}>{note}</p>
        </div>
        <button
          type="button"
          aria-pressed={showTable}
          aria-label={`Show ${title.toLowerCase()} as a table`}
          onClick={() => setShowTable(!showTable)}
          className={`h-7 shrink-0 cursor-pointer rounded-[7px] border px-2.5 text-[12px] font-semibold ${button}`}
        >
          {showTable ? 'Chart' : 'Table'}
        </button>
      </div>

      {showTable ? (
        <div className="mt-3 max-h-[260px] overflow-auto [scrollbar-gutter:stable]">
          <table className="w-full text-right text-[12.5px] tabular-nums">
            <thead>
              <tr className={mutedText}>
                <th className="py-1.5 text-left font-semibold">Date</th>
                {series.map(({ name }) => (
                  <th key={name} className="py-1.5 pl-3 font-semibold">
                    {name}
                  </th>
                ))}
                {stacked && <th className="py-1.5 pl-3 font-semibold">Total</th>}
              </tr>
            </thead>
            <tbody className={`divide-y ${divide}`}>
              {points.map(({ label, values }) => (
                <tr key={label}>
                  <th className="py-1.5 text-left font-semibold">{label}</th>
                  {values.map((value, index) => (
                    <td key={series[index].name} className="py-1.5 pl-3">
                      {format(value)}
                    </td>
                  ))}
                  {stacked && <td className="py-1.5 pl-3 font-bold">{format(sum(values))}</td>}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : (
        <>
          <div className="mt-3 flex flex-wrap items-center gap-x-4 gap-y-1 text-[12px]">
            <span className="font-bold">{current.label}</span>
            {series.map(({ name, color }, index) => (
              <span key={name} className="inline-flex items-center gap-1.5">
                <span
                  aria-hidden="true"
                  className="h-2.5 w-2.5 rounded-[3px]"
                  style={{ backgroundColor: color }}
                />
                <span className={mutedText}>{name}</span>
                <strong>{format(current.values[index])}</strong>
              </span>
            ))}
            {stacked && (
              <span>
                <span className={mutedText}>Total</span> <strong>{format(sum(current.values))}</strong>
              </span>
            )}
          </div>

          {/* Hidden from screen readers: the table has the same values. */}
          <div aria-hidden="true" className="mt-4 flex">
            <div className={`relative mr-2 h-[160px] w-12 shrink-0 text-[11px] ${mutedText}`}>
              {ticks.map((tick) => (
                <span
                  key={tick}
                  className="absolute right-0 translate-y-1/2 leading-none tabular-nums"
                  style={{ bottom: `${(tick / top) * 100}%` }}
                >
                  {format(tick)}
                </span>
              ))}
            </div>

            <div className="relative min-w-0 flex-1">
              <div className="absolute inset-x-0 top-0 h-[160px]">
                {ticks.map((tick) => (
                  <span
                    key={tick}
                    className={`absolute inset-x-0 border-t ${gridColor}`}
                    style={{ bottom: `${(tick / top) * 100}%` }}
                  />
                ))}
              </div>
              <div className="relative flex">
                {points.map(({ label, values }, index) => (
                  <div
                    key={label}
                    data-testid="chart-point"
                    onMouseEnter={() => setSelected(index)}
                    // For touch screens, where there is no hover.
                    onClick={() => setSelected(index)}
                    className="min-w-0 flex-1 cursor-pointer text-center"
                  >
                    <div
                      className={`flex h-[160px] rounded-t-md px-[12%] ${
                        stacked
                          ? 'flex-col-reverse items-center'
                          : 'items-end justify-center gap-0.5'
                      } ${index === active ? 'bg-[#7C5CFF]/15' : ''}`}
                    >
                      {values.map((value, seriesIndex) => (
                        <span
                          key={series[seriesIndex].name}
                          // The gap under a stacked part is padding, so it comes out of the part
                          // and the column keeps its true height.
                          className={`w-full max-w-6 bg-clip-content ${
                            stacked && seriesIndex > 0 && value > 0 ? 'pb-0.5' : ''
                          } ${stacked && seriesIndex < values.length - 1 ? '' : 'rounded-t'}`}
                          style={{
                            height: `${(value / top) * 100}%`,
                            backgroundColor: series[seriesIndex].color,
                          }}
                        />
                      ))}
                    </div>
                    <span
                      className={`mt-1.5 block text-[11px] whitespace-nowrap ${
                        index === active ? 'font-bold' : mutedText
                      }`}
                    >
                      {points.length <= MAX_LABELS || (points.length - 1 - index) % 2 === 0
                        ? label.replace(/^\w+ (?=\d)/, '')
                        : ' '}
                    </span>
                  </div>
                ))}
              </div>
            </div>
          </div>
        </>
      )}
    </section>
  );
}

interface BarListProps {
  theme: Theme;
  title: string;
  note: string;
  items: { label: string; value: number; /** Shown after the bar. */ text: string; color?: string }[];
}

/** Horizontal bars to compare a few named values. Bar lengths are relative to the largest. */
export function BarList({ theme, title, note, items }: BarListProps) {
  const { panel, mutedText } = getAdminStyles(theme);
  const headingId = useId();
  const max = Math.max(1, ...items.map((item) => item.value));
  return (
    <section aria-labelledby={headingId} className={`min-w-0 rounded-[14px] border p-4 sm:p-5 ${panel}`}>
      <h2 id={headingId} className="text-[15px] font-bold">
        {title}
      </h2>
      <p className={`text-[12px] ${mutedText}`}>{note}</p>
      <ul className="mt-3.5 space-y-3 text-[12.5px]">
        {items.map(({ label, value, text, color = '#3B82F6' }) => (
          <li key={label}>
            <div className="flex justify-between gap-2">
              <span className="truncate font-medium">{label}</span>
              <span className="shrink-0 font-semibold tabular-nums">{text}</span>
            </div>
            <div
              aria-hidden="true"
              className="mt-1 h-2 rounded-r"
              style={{ width: `${(value / max) * 100}%`, backgroundColor: color }}
            />
          </li>
        ))}
      </ul>
    </section>
  );
}
