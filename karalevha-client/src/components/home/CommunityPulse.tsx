import { Link } from 'react-router-dom';
import { FolderGit2, Newspaper } from 'lucide-react';
import { Post, Project } from '../../types';
import { timeAgo } from '../../utils/time';

interface CommunityPulseProps {
  projects: Project[] | null | undefined;
  posts: Post[] | null | undefined;
}

/** Topluluk nabzı: istatistiklerin altında ince şerit; kulüpte paylaşılan en son proje ya da akış gönderisi. */
export default function CommunityPulse({ projects, posts }: CommunityPulseProps) {
  // En son paylaşım: en yeni proje ile en yeni gönderiden hangisi daha yeniyse
  const latestProject = projects?.[0];
  const latestPost = posts?.[0];
  const latest =
    latestProject && (!latestPost || latestProject.createdAt >= latestPost.createdAt)
      ? { icon: FolderGit2, who: latestProject.owner, kind: 'proje', text: latestProject.title, at: latestProject.createdAt, to: `/projeler/${latestProject.id}` }
      : latestPost
        ? { icon: Newspaper, who: latestPost.user?.username ?? 'Biri', kind: 'gönderi', text: latestPost.content, at: latestPost.createdAt, to: `/akis#gonderi-${latestPost.id}` }
        : null;

  const cell = 'flex items-center gap-3 min-w-0 px-4 py-2.5';

  return (
    <section aria-label="Topluluk nabzı" className="mt-4 kart">
      {latest ? (
        <Link to={latest.to} className={`${cell} group hover:bg-white/[0.03] transition-colors`}>
          <latest.icon className="w-4 h-4 shrink-0 text-tebesir-silik group-hover:text-isaret transition-colors" aria-hidden="true" />
          <p className="min-w-0 flex-1 text-sm text-tebesir-soluk truncate">
            <span className="font-medium text-tebesir">{latest.who}</span> · {latest.kind}: <span className="text-tebesir">{latest.text}</span>
          </p>
          <time dateTime={latest.at} className="veri shrink-0">{timeAgo(latest.at)}</time>
        </Link>
      ) : (
        <div className={`${cell} min-h-[44px]`}>
          <p className="text-sm text-tebesir-silik">{projects === undefined ? '' : 'Henüz paylaşım yok.'}</p>
        </div>
      )}
    </section>
  );
}
