namespace Onyx.WindowsCheck;

/// <summary>Everyday requests, written by hand, in which every word is heard right. None of them may change, whatever names are on the list.</summary>
internal static class EarSentences
{
    public static IReadOnlyList<(string Kind, string Text)> All { get; } = Raw.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Aggregate((Kind: "", All: new List<(string, string)>()), (a, l) =>
    {
        if (l.StartsWith('#')) return (l[1..].Trim(), a.All);
        a.All.AddRange(l.Split(" / ").Select(s => (a.Kind, s)));
        return a;
    }).All;

    private const string Raw = """
        # open
        open notepad / open the calculator / open my downloads / open chrome / open discord please / open the settings / open file explorer / open youtube / open spotify / open whatsapp
        open the last document I worked on / open a new tab / open a new window / open the budget spreadsheet / open my photos / open paint / open google maps / open gmail / open netflix / open twitch
        open tiktok on my browser / open instagram / open the task manager / open steam / open valorant / open minecraft / open roblox / open the epic games launcher / open obs / open capcut
        open canva and start a new poster / open figma / open notion / open slack / open zoom / open teams / open the microsoft store / open word / open excel / open powerpoint
        launch the camera / launch fortnite / start vs code / start blender / start the snipping tool / bring up the control panel / bring up the weather / show me the desktop / show my calendar / show the clock
        # windows
        close this window / close the browser / close all the tabs / close notepad / close everything except chrome / minimize this / maximize the window / switch to discord / switch to the other window / go back to the last tab
        go to the next tab / put the window on the left / move this to the second screen / make it full screen / leave full screen / restore the window / snap this to the right / bring the browser to the front / hide this / switch to the spreadsheet
        # web
        search for flights to istanbul / search for cheap hotels in dubai / google the weather in kuwait city / look up how to boil eggs / search youtube for lofi beats / find a recipe for lasagna / find a recipe for machboos / look up the capital of mongolia / search amazon for a usb hub / find me a dentist near salmiya
        search for the best ramen in tokyo / search for playstation deals / look up the score of the match / find the lyrics of that song / search for airpods pro / look up kubernetes pods / search reddit for keyboard advice / find a video about knitting / search for the cast of friends / look up symptoms of anemia
        search for nvidia drivers / look up the population of jahra / search for iphone cases / search for wifi routers / look up tahini / search for hummus recipes / find a barista course / search for karak near me / look up the word serendipity / find a map of the metro
        # music
        play some music / pause the music / play the next song / skip this one / turn it up / turn it down / mute the sound / unmute / play that song again / play something calm
        play fairuz / play um kulthum on youtube / play the weeknd / play a podcast about history / play my gym playlist / play coldplay / play drake / play the lion king soundtrack / resume the video / rewind ten seconds
        set the volume to fifty / volume up / volume down a little / skip the ad / go forward one minute / play it at double speed / turn on subtitles / play lofi hip hop / shuffle my playlist / like this song
        # writing
        write a short poem about the sea / write down that the milk is out / type hello world / make a list of things to pack / write a shopping list with eggs bread and milk / make the title bold / make this paragraph shorter / fix the spelling in this text / translate this to arabic / translate this to french
        summarize this page / summarize this article in three lines / rewrite this so it sounds polite / write a thank you note / add a heading that says notes / put a line under the title / copy this paragraph / paste it here / undo that / redo it
        select everything / find the word invoice in this document / replace blue with green / make the font bigger / center the text / add bullet points / write the date at the top / start a new page / save the file / save it as a pdf
        # sheets
        make a sheet with my expenses / add a column for the price / sort the table by date / sum the second column / make a chart of the sales / make the first row bold / add three empty rows / put borders around the table / highlight the highest number / calculate the average of these numbers
        format the amounts as dinars / freeze the top row / filter the list by city / merge these cells / write 250 in cell B4 / fill the names down / make a table of the months / rename the sheet to budget / count the rows / show the total in kwd
        # send
        send an email to my boss / send a message to my mom / send it / send the photo to my sister / text my brother that I'm running late / tell sara I'm on my way / tell omar the meeting moved / reply to him / reply that I agree / answer the last message
        send khaled the address / text dana happy birthday / message the team that we start at nine / write to the landlord about the heater / email the invoice to the accountant / ask fatima if she is coming / tell him no / tell her I said thanks / forward this email to ahmed / send good morning to the family group
        call my dad / call the restaurant / ring ali / start a video call with yousef / send a voice note / reply to noura in arabic / prepare an answer but don't send it / answer all the open chats / send the location to hussain / message mariam on instagram
        # delete
        delete this file / delete the last email / delete the old screenshots / empty the recycle bin / remove the second row / delete that message / uninstall this app / clear my history / remove the background / delete the folder on the desktop
        # terminal
        open the terminal / open powershell / open the command prompt / run the tests / run npm install / open the registry editor / restart the server / show me the git log / open cmd as admin / run the build script
        # power
        shut down the pc / restart the computer / put the computer to sleep / lock the screen / log out / turn off the screen / turn on dark mode / turn off bluetooth / connect to the wifi / turn on airplane mode
        # questions
        what time is it / what's the date today / how warm is it outside / what's on my screen / who won the world cup in 2018 / how many days until ramadan / what is fifteen percent of eighty / what does this error mean / what's the capital of peru / how do I tie a tie
        what is the plural of octopus / who wrote hamlet / how far is the moon / what did I ask you before / how long is the flight to london / what's eighteen times twelve / is it going to rain tomorrow / when is the next holiday / how much is a hundred dollars in dinars / what's the difference between a crocodile and an alligator
        what's a quaternion / explain photosynthesis / what does ibuprofen do / what is cortisol / how do vaccines work / what is a bitcoin / who is the president of brazil / when was the pyramid built / what is umami / how do you spell rhythm
        # hospital
        when is the dentist open / how much is a cleaning / how much is a root canal / what are the clinic hours / is there a pediatrician today / book me an appointment for tuesday / how much is an x-ray / what does the dermatologist charge / which department does braces / is the lab open on friday
        what does an mri cost / how much is a blood test / when does the pharmacy close / show me the insurance list / how much is botox / what is the price of laser hair removal / which floor is radiology / what is the fee for a consultation / is the emergency room open / do they do vitamin d tests
        # reminders
        remind me to drink water / remind me at five to call the bank / set a timer for ten minutes / set an alarm for seven / add milk to my shopping list / put the meeting in my calendar / what's on my calendar tomorrow / move the meeting to monday / cancel the alarm / remember that my car is in the garage
        # screen
        click on the blue button / click ok / click on the search box / scroll down / scroll up a bit / scroll to the bottom / zoom in / zoom out / take a screenshot / press enter
        press escape / click on the second result / click on login / right click on it / drag it to the folder / open the menu / tick the box / choose the last option / go back / refresh the page
        # shopping
        order a pizza / find a cheap laptop / compare these two phones / add it to the cart / track my order / find shoes in size 43 / look for a black hoodie / show me sofas under two hundred / find a gift for a teacher / check my talabat order
        # games
        what rank am I in valorant / how do I beat the ender dragon / find a guide for elden ring / mute the lobby / open the discord overlay / start recording my game / clip that / how do I craft a beacon / look up genshin impact codes / show my fps
        # slang
        yalla open youtube / habibi play some music / khalas stop the video / bro what is this / lol close that / gonna need a bigger font here / inshallah tomorrow remind me / wanna watch a movie / gimme the weather / shukran that's all
        nah leave it / ok cool / hmm let me think / yo open spotify / wallah it's hot today / mashallah nice photo / open the doc asap / dunno just pick one / btw what time is it / open whatever I had before
        # school
        open my biology notes / quiz me on chapter three / explain mitosis simply / make flashcards from this page / what's the derivative of x squared / write an outline for my essay / cite this in apa style / check my grammar / solve this equation / how many words is this
        # work
        open the quarterly report / find the contract from last year / make a presentation about safety / rename this file to final / zip this folder / share my screen / join the meeting / mute myself / turn my camera off / record this meeting
        print two copies / scan this document / change the wallpaper / find the pdf I downloaded yesterday / open the invoice from march / make a folder called receipts / move these files to the usb / where did I save the logo / back up my documents / extract the zip
        # home
        how do I clean a coffee machine / how long do I cook rice / what goes with grilled salmon / find a plumber / how do I remove a wine stain / what's a good name for a kitten / how do I fix a leaking tap / find a knafeh recipe / how do I make shakshuka / convert two cups to grams
        # travel
        show me the route to the airport / how long is the drive to khobar / find a hotel in muscat / check in for my flight / what's the time in sydney / do I need a visa for georgia / find a beach near me / what is the exchange rate for the lira / book a table for four / how do I get to marina mall
        # pictures
        draw a cat on a skateboard / make a picture of a desert at night / make the sky darker / crop this photo / make it look like a watercolor / draw a logo with a palm tree / change the background to white / make an icon of a rocket / make it more colorful / draw a cartoon camel
        # arabic
        افتح يوتيوب / افتح الواتساب / افتح ملف جديد / سكر النافذة / شغل موسيقى / وقف الفيديو / كم الساعة / شنو الطقس اليوم / ابحث عن مطعم قريب / اكتب رسالة لأخوي
        ارسل لسارة اني بتأخر / رد عليه وقله تمام / كم سعر تنظيف الأسنان / متى يفتح المختبر / ترجم هذا للإنجليزي / لخص هالصفحة / صور الشاشة / ارفع الصوت / نزل الصوت شوي / روح للصفحة الثانية
        احذف آخر رسالة / ذكرني اشرب ماي / افتح التقويم / شغل سورة الكهف / منو كتب هالكتاب / كم يوم باقي على رمضان / افتح الاعدادات / طفي الجهاز / دور على كرسي مكتب / شنو معنى هالكلمة
        # mixed
        افتح netflix وشغل الحلقة الجاية / play أغنية هادية / open the ملف / search for عباية online / ارسل the photo to dana / كم سعر the braces / سو لي sheet للمصاريف / close هالنافذة / شنو معنى deadline / write مرحبا in notepad
        # player and mega
        play lofi beats on youtube / open the first video / open the fried rice video from the recommendations / skip like 30 seconds / go back a minute / go to minute seventy / go to nine thirty-five / get to minute 52 / make the screen big / turn the volume up to 40
        search for old cars / open the second video / pause the video on youtube / resume the video / go to spotify and play some music / ask mega to compare three laptops / how far is mega / stop mega / close it and don't save / my car is parked at B2
        # near a name
        draw a maze / solve this maze / open the corn maize page / buy mace spray / search for mays / open the page about velour / find a velvet sofa / look up quills / find a quilt pattern / search for sand rock climbing
        open the tab center / show me a table center piece / find burnt ends / look up peanut butter / open the burnt toast video / play street music / open the streaming page / find a stream near me / show the zone / look up zebras
        find a hen house / play the horn section / open the dorm list / look up dorsal fins / find a mike stand / look up ravioli / find a castle in spain / look up kerosene / show the pager / look up lorry prices
        find a torn page / open the turban shop / search for vans / look up karim benzema / find sandals / open the marathon map / look up ferns / show me orion / search for a kestrel / find a mirror
        show the merit list / look up melodies / find a nadir point / open the needle exercise / look up hanging plants / find a tarp / search for pebbles / open the vendor list / look up velcro / open the taxi page
        """;
}
