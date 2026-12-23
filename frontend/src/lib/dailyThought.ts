export interface Quote {
  text: string;
  author: string;
}

const QUOTES: Quote[] = [
  { text: 'Arise, awake, and stop not till the goal is reached.', author: 'Swami Vivekananda' },
  { text: 'Dream, dream, dream. Dreams transform into thoughts and thoughts result in action.', author: 'A. P. J. Abdul Kalam' },
  { text: 'The only way to do great work is to love what you do.', author: 'Steve Jobs' },
  { text: 'Take up one idea. Make that one idea your life.', author: 'Swami Vivekananda' },
  { text: 'You miss 100% of the shots you don’t take.', author: 'Wayne Gretzky' },
  { text: 'Great things are not done by impulse, but by a series of small things brought together.', author: 'Vincent van Gogh' },
  { text: 'If you want to shine like a sun, first burn like a sun.', author: 'A. P. J. Abdul Kalam' },
  { text: 'Don’t watch the clock; do what it does. Keep going.', author: 'Sam Levenson' },
  { text: 'Knowing is not enough; we must apply. Willing is not enough; we must do.', author: 'Johann Wolfgang von Goethe' },
  { text: 'Live as if you were to die tomorrow. Learn as if you were to live forever.', author: 'Mahatma Gandhi' },
  { text: 'Opportunities don’t happen. You create them.', author: 'Chris Grosser' },
  { text: 'Life is like riding a bicycle. To keep your balance, you must keep moving.', author: 'Albert Einstein' },
  { text: 'Excellence is a continuous process and not an accident.', author: 'A. P. J. Abdul Kalam' },
  { text: 'Start where you are. Use what you have. Do what you can.', author: 'Arthur Ashe' },
  { text: 'The best way to predict the future is to invent it.', author: 'Alan Kay' },
  { text: 'If you haven’t found it yet, keep looking. Don’t settle.', author: 'Steve Jobs' },
  { text: 'Hard work beats talent when talent doesn’t work hard.', author: 'Tim Notke' },
  { text: 'Well done is better than well said.', author: 'Benjamin Franklin' },
  { text: 'If opportunity doesn’t knock, build a door.', author: 'Milton Berle' },
  { text: 'Whether you think you can, or you think you can’t, you’re right.', author: 'Henry Ford' },
  { text: 'Make it work, make it right, make it fast.', author: 'Kent Beck' },
  { text: 'It does not matter how slowly you go as long as you do not stop.', author: 'Confucius' },
  { text: 'I have not failed. I’ve just found 10,000 ways that won’t work.', author: 'Thomas Edison' },
  { text: 'Do one thing every day that scares you.', author: 'Mary Schmich' },
  { text: 'Quality is never an accident; it is always the result of intelligent effort.', author: 'John Ruskin' },
  { text: 'Talk is cheap. Show me the code.', author: 'Linus Torvalds' },
  { text: 'What you do today can improve all your tomorrows.', author: 'Ralph Marston' },
  { text: 'Your time is limited, so don’t waste it living someone else’s life.', author: 'Steve Jobs' },
  { text: 'Nothing will work unless you do.', author: 'Maya Angelou' },
  { text: 'First, solve the problem. Then, write the code.', author: 'John Johnson' },
  { text: 'Energy and persistence conquer all things.', author: 'Benjamin Franklin' },
  { text: 'Act as if what you do makes a difference. It does.', author: 'William James' },
  { text: 'Simplicity is prerequisite for reliability.', author: 'Edsger W. Dijkstra' },
  { text: 'The future belongs to those who learn more skills and combine them in creative ways.', author: 'Robert Greene' },
  { text: 'Stay hungry. Stay foolish.', author: 'Steve Jobs' },
  { text: 'The secret of change is to focus all of your energy not on fighting the old, but on building the new.', author: 'Dan Millman' },
];

export type PartOfDay = 'morning' | 'afternoon' | 'evening';

/** Morning until 12, afternoon until 5 pm, then evening, in the browser's time. */
export function partOfDay(date: Date = new Date()): PartOfDay {
  const hour = date.getHours();
  if (hour < 12) return 'morning';
  if (hour < 17) return 'afternoon';
  return 'evening';
}

const PARTS: PartOfDay[] = ['morning', 'afternoon', 'evening'];

/** The quote of the home page: a new one each morning, afternoon and evening, and new ones every day. */
export function getDailyQuote(date: Date = new Date()): Quote {
  const start = new Date(date.getFullYear(), 0, 0);
  const day = Math.floor((date.getTime() - start.getTime()) / 86_400_000);
  return QUOTES[(day * PARTS.length + PARTS.indexOf(partOfDay(date))) % QUOTES.length];
}

export const DAILY_QUOTE_COUNT = QUOTES.length;
