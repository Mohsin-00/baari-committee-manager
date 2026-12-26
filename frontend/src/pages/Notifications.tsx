import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { Link } from 'react-router';
import { api } from '../api/client';
import { queries } from '../api/queries';
import { useI18n } from '../i18n';
import { describeNews, newsLink } from '../lib/describe';
import { Facts } from '../ui/Facts';
import { LoadError, Loading } from '../ui/Notices';
import { UrduNames } from '../ui/UrduNames';
import './notifications.css';

export function Notifications() {
  const { t, f } = useI18n();
  const client = useQueryClient();
  const { data, error, refetch } = useQuery(queries.notifications());
  // Opening the page counts as reading, but what was new stays marked during this visit.
  const [fresh, setFresh] = useState<ReadonlySet<string>>(new Set());
  const unread = data?.filter((item) => !item.read) ?? [];
  if (unread.some((item) => !fresh.has(item.id))) setFresh(new Set([...fresh, ...unread.map((item) => item.id)]));

  const anyUnread = unread.length > 0;
  useEffect(() => {
    if (!anyUnread) return;
    api.post('/notifications/read').then(
      () => client.setQueryData(queries.notifications().queryKey, (old) => old?.map((item) => ({ ...item, read: true }))),
      () => {}, // They stay unread and are tried again next time.
    );
  }, [anyUnread, client]);

  return (
    <div className="page page-narrow stack">
      <title>{`${t.news.title} · ${t.app.name}`}</title>
      <UrduNames among={data?.flatMap((item) => Object.values(item.data)) ?? []} />
      <h1>{t.news.title}</h1>
      {error && !data ? <LoadError error={error} retry={() => void refetch()} />
        : !data ? <Loading />
        : data.length === 0 ? <p className="quiet">{t.news.empty}</p>
        : (
          <ul className="sheet news">
            {data.map((item) => (
              <li key={item.id}>
                <Link to={newsLink(item)} className={fresh.has(item.id) ? 'news-item news-fresh' : 'news-item'}>
                  <span className="news-text">{describeNews(item, t, f)}</span>
                  <Facts>{item.data.committee}{f.moment(item.createdAt)}</Facts>
                </Link>
              </li>
            ))}
          </ul>
        )}
    </div>
  );
}
