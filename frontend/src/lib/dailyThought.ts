const THOUGHTS = [
  'Small steps every day add up. Apply to the one job you really want today.',
  'Your next role is looking for you too.',
  'Every no brings you closer to the right yes.',
  'Learn one new thing today. It will show in your next interview.',
  'Reach out to one person at a company you admire.',
  'Progress, not perfection. Send that application.',
  'Rest is part of the work. Come back fresh tomorrow.',
  'A clear resume opens more doors than a long one.',
  'Ask for what you are worth, and be ready to show why.',
  'Practise the answer you are most afraid of being asked.',
  'Good work is noticed. Write down what you shipped this week.',
  'One thoughtful application beats ten rushed ones.',
  'Curiosity is a skill. Ask one more question in your next interview.',
  'The right team will value what makes you different.',
  'Follow up. A short, kind message is often remembered.',
  'Today is a good day to update your profile.',
  'Be patient with the search and kind to yourself.',
  'Small wins count. Celebrate the interview you just got.',
  'Show what you built, not only what you know.',
  'Your story matters. Tell it in a few clear lines.',
  'Every expert was once a beginner who kept going.',
  'Read the job twice, then write to its needs.',
  'Confidence comes from preparation. Prepare one thing today.',
  'Keep learning in public. Share what you made.',
  'The best time to start was yesterday. The next best is now.',
  'Look for teams where you will grow, not only for titles.',
  'A good question shows more than a perfect answer.',
  'Your effort today is your offer letter tomorrow.',
  'Stay open: the right job may not have the title you expect.',
  'Finish strong. Send the application you saved last week.',
];

/** A thought for the home page. It changes every day and is the same all day. */
export function getDailyThought(date: Date = new Date()): string {
  const start = new Date(date.getFullYear(), 0, 0);
  const day = Math.floor((date.getTime() - start.getTime()) / 86_400_000);
  return THOUGHTS[day % THOUGHTS.length];
}

export const DAILY_THOUGHT_COUNT = THOUGHTS.length;
