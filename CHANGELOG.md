# NitroJackpot Changelog

## 1.0.0 (2026-12-02)

First release. An online casino for Car Mechanic Simulator 2027, opened at **nitrojackpot.com** in the BlastCoreOS browser.

### Requirements
* Car Mechanic Simulator 2027 Demo with MelonLoader 0.7.2.
* CMS 2027 UITK Framework 0.4.1 or newer (required).
* BlastCoreOS 0.2.1 or newer (required).
* Simple Console (optional, console commands).

### Casino
* Lobby with the four games, the car of the week and a short "How it works".
* Cashier: buy and sell chips with money from your Redline Bank account. 1 chip = 100 CR, no fees, no limits on deposits, withdrawals or bets.
* Settings (gear icon): luck setting, display options and your stats (chips bought and sold, rounds played, total bet, biggest win, net result).
* Amounts in games can show their value in CR next to the chips (Settings, "Show CR value", on by default).
* Every bet and its result are saved before the animation starts: closing the page in the middle of a game does not undo the bet or lose the win.
* Chips, prizes, stats and settings are stored per game save.

### Luck
* Realism (default): real casino odds, the house wins in the long run.
* Luck is on my side: good results a bit more often, roughly break even.
* I'm a lucky one: good results much more often, the casino pays you.
* A LUCKY! badge shows when your luck changed the result.

### Blackjack
* Hit, stand, double (also after a split), insurance.
* Split pairs and split again, up to 4 hands. Split aces get one card each.
* Blackjack pays 3 to 2, dealer stands on all 17s.
* A hand in progress waits for you when you leave the page.

### Nitro Reels (slots)
* Car part symbols with NITRO as the wild. Three of a kind pays chips or free spins, any NITRO gives a free spin.
* Car of the week: one of the three most expensive cars in your game, rotating every game week, read from the game data.
* About 1 in 1000 spins wins the car. Claim it on nitrojackpot.com/prizes within 5 game days and it is delivered to your parking lot, brand new.
* A spin costs 10 chips, free spins are used first. PAYS table on the page.

### Roulette
* European roulette with a spinning wheel and a ball that drops into its pocket.
* Bets on numbers, red or black, odd or even, low or high, dozens and columns.
* Bets stay on the table after a spin: spin again, UNDO, CLEAR or REBET. Last numbers history.

### Texas Hold'em Poker
* No Limit Hold'em, six seats: you and five bots with faces, names and hidden playing styles.
* Five tables from Garage Game (blinds 1/2) to Nitro Room (10,000/20,000), buy in for 40, 100 or 200 big blinds, TOP UP between hands, LEAVE any time.
* All in shows everyone's chance to win in percent, updated on the turn and river.
* Showdown highlights the winning hand and names it. The table waits for CONTINUE after each hand.
* Option to show the bots' playing styles (Settings, off by default).

### Console commands (Simple Console)
* `nj_status`, `nj_luck [realism|lucky|verylucky]`.
* Cheats for testing: `nj_chips <N>`, `nj_win_car`.
