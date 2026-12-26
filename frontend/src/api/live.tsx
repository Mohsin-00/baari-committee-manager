import type { HubConnection } from '@microsoft/signalr';
import { useQueryClient } from '@tanstack/react-query';
import { createContext, type ReactNode, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react';
import { currentToken } from './client';
import { queries } from './queries';
import type { Draw, Notification } from './types';

interface Live {
  connected: boolean;
  /** Joins the draw room and reports who else is in it. Returns a function that leaves. */
  enterDraw: (drawId: string, onAudience: (memberIds: string[]) => void) => () => void;
}

const LiveContext = createContext<Live>({ connected: false, enterDraw: () => () => {} });
export const useLive = () => useContext(LiveContext);

/** Keeps every open page up to date while somebody is signed in. */
export function LiveProvider({ userId, children, onNews }: { userId: string | null; children: ReactNode; onNews: (news: Notification) => void }) {
  const client = useQueryClient();
  const connection = useRef<HubConnection | null>(null);
  const room = useRef<{ drawId: string; onAudience: (memberIds: string[]) => void } | null>(null);
  const [connected, setConnected] = useState(false);
  const newsHandler = useRef(onNews);
  useEffect(() => { newsHandler.current = onNews; }, [onNews]);

  useEffect(() => {
    if (!userId) return;
    let stopped = false;
    let retry: ReturnType<typeof setTimeout> | undefined;

    const online = async (hub: HubConnection) => {
      setConnected(true);
      if (room.current) await hub.invoke('EnterDraw', room.current.drawId).catch(() => null);
    };

    (async () => {
      // Loaded on demand: the landing page doesn't need it.
      const { HubConnectionBuilder, LogLevel } = await import('@microsoft/signalr');
      if (stopped) return;
      const hub = new HubConnectionBuilder()
        .withUrl('/hubs/live', { accessTokenFactory: currentToken })
        .withAutomaticReconnect({ nextRetryDelayInMilliseconds: ({ previousRetryCount }) => Math.min(1000 * 2 ** previousRetryCount, 15_000) })
        .configureLogging(LogLevel.None)
        .build();
      connection.current = hub;

      hub.on('CommitteeChanged', () => void client.invalidateQueries({ predicate: ({ queryKey: [kind] }) => kind !== 'proof' && kind !== 'about' && kind !== 'draw' }));
      hub.on('DrawChanged', (draw: Draw) => client.setQueryData(queries.draw(draw.committeeId, draw.id).queryKey, draw));
      hub.on('DrawAudience', (drawId: string, memberIds: string[]) => { if (room.current?.drawId === drawId) room.current.onAudience(memberIds); });
      hub.on('Notified', (news: Notification) => {
        client.setQueryData(queries.notifications().queryKey, (old) => old && [news, ...old.filter((other) => other.id !== news.id)]);
        newsHandler.current(news);
      });
      hub.onreconnecting(() => setConnected(false));
      hub.onreconnected(() => {
        void online(hub);
        // Anything may have happened in the meantime.
        void client.invalidateQueries({ predicate: ({ queryKey: [kind] }) => kind !== 'proof' && kind !== 'about' });
      });

      const start = async () => {
        try {
          await hub.start();
          if (stopped) await hub.stop();
          else await online(hub);
        } catch {
          if (!stopped) retry = setTimeout(() => void start(), 5000);
        }
      };
      hub.onclose(() => { setConnected(false); if (!stopped) retry = setTimeout(() => void start(), 5000); });
      await start();
    })();

    return () => {
      stopped = true;
      clearTimeout(retry);
      setConnected(false);
      void connection.current?.stop();
      connection.current = null;
    };
  }, [client, userId]);

  const enterDraw = useCallback<Live['enterDraw']>((drawId, onAudience) => {
    room.current = { drawId, onAudience };
    if (connection.current?.state === 'Connected') void connection.current.invoke('EnterDraw', drawId).catch(() => null);
    return () => {
      room.current = null;
      if (connection.current?.state === 'Connected') void connection.current.invoke('LeaveDraw', drawId).catch(() => null);
    };
  }, []);

  const value = useMemo(() => ({ connected, enterDraw }), [connected, enterDraw]);
  return <LiveContext value={value}>{children}</LiveContext>;
}
