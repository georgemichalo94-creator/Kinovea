/**
 * Swim Race Analysis – backend σε Google Sheets για το πάνελ "Ανάλυση αγώνα κολύμβησης" του Kinovea.
 *
 * Μπαίνει ως ξεχωριστό αρχείο (π.χ. SwimRaceAnalysis.gs) σε υπάρχον project Apps Script, όπως το KOE App:
 * δεν ορίζει onOpen / doGet / doPost, ώστε να μη συγκρούεται με τον κώδικα που υπάρχει ήδη.
 * Οι συναρτήσεις εισόδου είναι swimOnOpen, swimDoGet, swimDoPost (και swimTryHandlePost για υπάρχον doPost).
 *
 * Τι κάνει:
 *   1. Δίνει στο Kinovea τη λίστα αθλητών από το φύλλο "Στοιχεία Αθλητών/τριων" (unique_id, ονοματεπώνυμο, σωματείο…).
 *   2. Δέχεται από το Kinovea τα γεγονότα που μαρκάρεις στο βίντεο (περάσματα, χεριές, δελφινισμοί, έξοδος, αποκόλληση, είσοδος)
 *      και υπολογίζει χεριές ανά τμήμα, φάσεις εκκίνησης/στροφών/τερματισμού, SR από τους χρόνους χεριών.
 *   3. Φτιάχνει ένα φύλλο ανά αγώνα με τύπους όπως το Excel ανάλυσης, σε ξεχωριστό spreadsheet αναφορών
 *      ("Αναλύσεις Αγώνων Κολύμβησης (Kinovea)"), ώστε το κύριο αρχείο να μένει ελαφρύ.
 *   4. Γράφει μία γραμμή ανά ανάλυση στο φύλλο "Αναλύσεις Αγώνων" του κύριου αρχείου, με το unique_id του αθλητή.
 *   5. Εξάγει το report σε PDF στον φάκελο "Swim Race Reports" του Drive.
 *   6. Κρατά τις elite αναφορές (φύλλο "Elite αναφορές") για το live Δ στα περάσματα στο Kinovea.
 *   7. Φτιάχνει το report, το PDF και τα γραφήματα στα αγγλικά όταν το ζητά το Kinovea (lang 'en', 2.7.7)· αλλιώς στα ελληνικά.
 *   8. Κρατά την κοινή μάθηση (2.9.7): οι απαντήσεις των αναλυτών στις αυτόματες προτάσεις από κάθε Kinovea που συνδέεται εδώ
 *      (μόνο αριθμοί, χωρίς ονόματα), στο φύλλο "Μάθηση Kinovea" του spreadsheet των αναφορών· κάθε Kinovea στέλνει τις δικές του
 *      και παίρνει των άλλων, ώστε να μαθαίνουν όλα μαζί.
 *   9. Βάζει κάθε PDF αναφοράς στο φύλλο "Αρχεία Αθλητών/τριων" του KOE App (2.10.0), με τον αριθμό μητρώου του αθλητή (profile_id),
 *      μία γραμμή ανά αγώνα, και το αρχείο στον φάκελο των αρχείων της εφαρμογής ώστε να ανοίγει από το KOE App. Για το πακέτο
 *      αποστολής του Kinovea δίνει και το ίδιο το PDF και τα email των προπονητών του αθλητή.
 *  10. Κρατά ένα μόνο αρχείο αναλύσεων (2.16.2): αν το Google δεν το ανοίξει για λίγο, ξαναδοκιμάζει και δίνει μήνυμα (ποτέ δεύτερο
 *      αρχείο)· όσα έγιναν ήδη δύο τα ενώνουν οι swimReportsFilesCheck (έλεγχος) και swimReportsFilesMerge (συγχώνευση).
 *  11. Κρατά την κοινή μάθηση της τεχνικής ανάλυσης (2.16.5): οι βαθμολογίες του προπονητή στα κριτήρια που μετρά το πρόγραμμα, με
 *      τη μέτρησή τους (μόνο αριθμοί και κωδικοί, χωρίς ονόματα), στο φύλλο "Μάθηση τεχνικής"· κάθε Kinovea στέλνει τις δικές του και
 *      παίρνει των άλλων, ώστε τα όρια και η αυτόματη αξιολόγηση να μαθαίνουν από όλους μαζί.
 *  12. Πιο γρήγορο report και PDF (2.16.6): οι εικόνες που δεν άλλαξαν (στιγμιότυπα, elite καρέ, γραφικά) μένουν στο φύλλο όταν
 *      ξαναφτιάχνεται (μετακινούνται, δεν κατεβαίνουν ξανά από το Drive), τα πλαίσια μπαίνουν όλα μαζί, και η απάντηση λέει πόσο
 *      κράτησε κάθε κομμάτι (timings: report, PDF, KOE App), που το Kinovea γράφει στο μήνυμα του PDF.
 *  13. Ο πίνακας της εκκίνησης και της στροφής στην αναφορά της τεχνικής (2.18.0): η εικόνα του Kinovea, μεγάλη, στην πρώτη σελίδα
 *      μετά τα νούμερα· η αξιολόγηση αρχίζει στην επόμενη σελίδα· το γράφημα της ταχύτητας ανά τμήμα δεν μπαίνει όταν υπάρχει ο
 *      πίνακας (μένει μόνο με σύγκριση, προηγούμενη ή elite, που ο πίνακας δεν δείχνει).
 *  14. Ο πίνακας πάντα στην πρώτη σελίδα (2.18.2): όταν μετά τα νούμερα δεν θα χωρούσε εκεί (πολλά νούμερα, π.χ. μια ανοιχτή στροφή
 *      πρόσθιο με σύγκριση), μπαίνει πριν από αυτά, αμέσως μετά τα πλακίδια· τα νούμερα ακολουθούν και η αξιολόγηση αρχίζει πάλι σε νέα
 *      σελίδα.
 *  15. Το μήκος χεριάς από την ταχύτητα και τη συχνότητα (2.19.0): στην καθαρή κολύμβηση το μήκος κύκλου (SL) είναι ταχύτητα × 60 ÷
 *      συχνότητα και η απόσταση ανά χεριά (DPS) το μισό του στο ελεύθερο / ύπτιο, σε κάθε τμήμα, σε κάθε 50άρι και στο σύνολο
 *      (ταχύτητα = συχνότητα × μήκος, όπως το ορίζουν οι αναλύσεις αγώνων). Πριν ήταν μέτρα ÷ χεριές του τμήματος: με μισές χεριές
 *      στα 10μ. έπαιρνε μόνο 2,22 / 2,00 / 1,82 (μισή χεριά στις πέντε = 10%). Όπου η συχνότητα είναι χεριές ÷ χρόνο (χωρίς χρόνους
 *      χεριών, ή με διορθωμένες χεριές) βγαίνει ο ίδιος αριθμός με πριν. Οι χεριές του τμήματος μένουν όπως είναι (μισές, όπως στο
 *      Excel). Το Kinovea 2.34.0 δείχνει τους ίδιους αριθμούς στο παράθυρο και στα γραφικά του βίντεο. Τα report ξαναφτιάχνονται
 *      μία φορά.
 *  16. Οι ταχύτητες των φάσεων της εκκίνησης και της στροφής (2.20.0): στην εκκίνηση μια γραμμή με τις ταχύτητες σήμα → είσοδος
 *      χεριών, είσοδος → έξοδος και έξοδος → 15· στις στροφές μια στήλη με την ταχύτητα έξοδος → +15. Οι τιμές είναι του Kinovea
 *      2.35.0 (από το κεφάλι, όπως και η υποβρύχια ταχύτητα της στροφής)· το report δείχνει μόνο τις τιμές. Τα report
 *      ξαναφτιάχνονται μία φορά.
 *  17. Καθαρότερο report, με τη σειρά των γεγονότων (2.21.0): η εκκίνηση σε μία γραμμή με τη σειρά που γίνονται (αντίδραση,
 *      βατήρας, πτήση, είσοδος, ταχύτητα σήμα → είσοδος, δελφινισμοί, έξοδος, ταχύτητα είσοδος → έξοδος, 15 και ταχύτητα έξοδος →
 *      15), χωρίς την είσοδο των ισχίων και τις ταχύτητες ισχίων και ποδιών· οι στροφές κι αυτές με τη σειρά τους (τελευταία χεριά
 *      → τοίχος, στροφή, κάτω από το νερό, έξοδος, +15, και μετά τα -5/+15). Τα report ξαναφτιάχνονται μία φορά.
 *  18. «Πού κρύβεται ο χρόνος» στη θέση του χρόνου-στόχου (2.23.0, SwimReportV2.gs): στην αναφορά της νέας μορφής, αντί για έναν
 *      τελικό χρόνο-στόχο, η μεγαλύτερη ευκαιρία και ο χάρτης της διαδρομής του αγώνα, με κάθε ζώνη (εκκίνηση, στροφές, κολύμβηση,
 *      τερματισμός, αλλαγές) φωτισμένη όσο χρόνο κρύβει· στη σελίδα του ρυθμού ο σημερινός χρόνος μοιρασμένος με τον ρυθμό της
 *      αναφοράς (ίδιος χρόνος, καλύτερη κατανομή). Οι προτάσεις όπως ήταν.
 *  19. Η υστέρηση από την αναφορά σε % (2.24.0, SwimReportV2.gs): κάθε φάση (εκκίνηση, κολύμβηση, στροφές, τερματισμός) με το πόσο
 *      πιο αργή είναι από την αναφορά (ή το ΑΡ) στην ίδια απόσταση και όλο τον χρόνο που χάνει, στη θέση του «κέρδους» της μισής
 *      απόστασης: στη 1η σελίδα η πιο αδύνατη φάση, στη 2η οι μπάρες της υστέρησης και ο χάρτης του χρόνου που χάνεται· οι προτάσεις με
 *      σειρά υστέρησης, χωρίς στόχους της μισής απόστασης (οι αριθμοί των προτάσεων από την αναφορά).
 *  20. Τα τελευταία μέτρα στην ίδια απόσταση (2.24.1, SwimReportV2.gs): η κάρτα «Τελευταία 15» συγκρίνει με το ΑΡ και την αναφορά
 *      μόνο όταν έχουν χρόνο στην ίδια απόσταση από το τέλος· ένας τελικός χωρίς χρόνο στα 85 (15, 25, 45, 50, 65, 75, 95, 100) έδινε
 *      τα δικά του τελευταία 25 απέναντι στα τελευταία 15 του αγώνα (−4.41 με μπλε). Τώρα «–» εκεί.
 *  21. Περιγραφή αντί για προτάσεις, και συμπέρασμα (2.25.0, SwimReportV2.gs), όπως τα ζήτησε ο αναλυτής: οι κάρτες της 2ης σελίδας
 *      λένε τι δείχνει η σύγκριση με την αναφορά (ή το ΑΡ) και τι σημαίνει, όχι τι να αλλάξει ο αθλητής (όχι «Πρόταση», «Στόχος»,
 *      σετ ή tempo trainer)· νέα σελίδα «Συμπέρασμα» αμέσως μετά: το αποτέλεσμα, πού βρίσκεται η διαφορά (εκκίνηση, κολύμβηση,
 *      στροφές, αλλαγές, τερματισμός: μαζί όλος ο αγώνας και όλη η διαφορά), πώς πήγε ο αγώνας (τα μισά ή τα σκέλη, η κολύμβηση από τη
 *      συχνότητα και το μήκος κύκλου, ο ΔΑΚ, η συχνότητα) και τα ευρήματα με τη σειρά του χρόνου που κρατούν, για να αποφασίσει ο
 *      προπονητής. Στη σελίδα του ρυθμού «Ο ίδιος χρόνος με την κατανομή της αναφοράς» (όχι «καλύτερη κατανομή»). Η σύντομη ανάλυση
 *      τέσσερις σελίδες (με το συμπέρασμα).
 *  22. Οι διαφάνειες του αγώνα (2.26.0, SwimReportV2.gs: SwimV2.slides), όπως τις ζήτησε ο αναλυτής: με το «slides» στο αίτημα του
 *      PDF (το πακέτο αποστολής του Kinovea 2.39.0) οι σελίδες της αναφοράς έρχονται και ως διαφάνειες 16:9 για το τέλος του βίντεο
 *      (3'' η καθεμία, με τη σειρά των σελίδων· η σύντομη ανάλυση οι δικές της) και ως αναρτήσεις 4:5 για τα social της ομοσπονδίας,
 *      μόνο με τα νούμερα του ίδιου του αγώνα (χωρίς ΑΡ, αναφορά και συμπέρασμα). Τα ίδια νούμερα με το PDF· το Kinovea βάζει το
 *      λογότυπο και ένα καρέ του βίντεο και τις κάνει εικόνες με τον Edge.
 *  23. Η εκκίνηση στο γράφημα της ανάρτησης «Ταχύτητα» (2.26.1, SwimReportV2.gs), όπως τη ζήτησε ο αναλυτής: το γράφημα ξεκινά
 *      από το τμήμα 0–15 (όπως το PDF και η διαφάνεια του βίντεο), όχι από τα 25.
 *  24. Η είσοδος του κεφαλιού (2.27.0, με το Kinovea 2.41.0), όπως τη ζήτησε ο αναλυτής: η εκκίνηση γράφει «Απόσταση εισόδου
 *      (κεφάλι)», «Ταχύτητα εισόδου (κεφάλι)», «σήμα → είσοδος κεφαλιού» (manual.entryHead, entryDistHead, entryVelHead) και οι
 *      ταχύτητες είναι από το κεφάλι ως το κεφάλι (και της στροφής, από το κεφάλι στην αποκόλληση)· οι αναλύσεις πριν από αυτό
 *      κρατούν την είσοδο των χεριών και τη γράφουν έτσι. Το ΑΡ, το elite και η προηγούμενη ανάλυση τεχνικής συγκρίνονται στην
 *      είσοδο μόνο όταν έχουν το ίδιο είδος εισόδου (αλλιώς κενό ή «–»).
 *  25. Ο έλεγχος της εξόδου (2.27.1, με το Kinovea 2.41.1), όπως τον διάλεξε ο αναλυτής («Μόνο έλεγχος»): όπου η ταχύτητα έξοδος →
 *      15 (+15) βγαίνει πιο αργή από την κολύμβηση μετά, το PDF τη γράφει όπως μετρήθηκε με ⚠ και μια γραμμή (manual.breakout15Slow,
 *      manual.turns[τοίχος].bo15Slow)· πριν, το Kinovea έφερνε την έξοδο πιο κοντά και η υποβρύχια μετά την ώθηση έβγαινε χαμηλή.
 *  26. Η έξοδος των ταχυτήτων στην αναφορά τεχνικής (2.27.2, με το Kinovea 2.41.2, ο κανόνας της εξόδου ξανά): το «τοίχος → έξοδος»
 *      των στροφών στο γράφημα «Ταχύτητα ανά τμήμα» (και του elite από τελικό) από την έξοδο των ταχυτήτων του Kinovea
 *      (swimSpeedsBreakout_: εκεί που η ταχύτητα έξοδος → +15 του Kinovea δίνει τον χρόνο ως τα +15), όχι από αυτή που μετρήθηκε: τα
 *      δύο τμήματα κάνουν μαζί όλο το «τοίχος → +15», όπως στο πάνελ, το PDF και το βίντεο. Η απόσταση γράφεται όπως μετρήθηκε.
 *  27. Τα ομαδικά με τους κολυμβητές τους (2.28.0, με το Kinovea 2.42.0): το Kinovea στέλνει τους τέσσερις κολυμβητές (relayLegs: ο
 *      αθλητής του KOE App του καθενός, από τον ΑΜ στα αποτελέσματα του KOE live, από όνομα και έτος, ή από τον αναλυτή) και τις αλλαγές
 *      (relayExchanges: η επαφή, τα πόδια από τον βατήρα, ο χρόνος, τα στιγμιότυπα). Κάθε κολυμβητής του KOE App παίρνει μία γραμμή στο
 *      «Αναλύσεις Αγώνων» (Race ID «<αγώνας>#<σκέλος>», Αγώνισμα «fs σκέλος» όπως τα σκέλη της βιβλιοθήκης, ώστε να μη μπαίνει στα PB
 *      των ατομικών, με τις τιμές του σκέλους του) και το PDF της ομάδας στο «Αρχεία Αθλητών/τριων» με τον δικό του profile_id (η
 *      περιγραφή μένει «ΑΡΧΕΙΟ ΑΝΑΛΥΣΗΣ ΑΓΩΝΑ», της λίστας του AppSheet). Στην αναφορά: τα ονόματα στα σκέλη, οι αλλαγές σε δική τους
 *      σελίδα με τα δύο στιγμιότυπα κάθε αλλαγής (το Kinovea τα βάζει στη θέση του {{SNAP:id}} όταν τυπώνει τις σελίδες), και η
 *      εκκίνηση κάθε κολυμβητή στη σκυτάλη απέναντι στο ατομικό του ρεκόρ στο αγώνισμα του σκέλους του (swimRelayPbs_).
 *  28. Οι σειρές της ημέρας για τη συντόμευση «Σειρά» του iPhone (2.29.0): action «heats» (με το token, χωρίς κλείδωμα) δίνει τις
 *      σειρές των αγώνων μιας ημέρας από τα live της ΚΟΕ (live.koe.org.gr), «ώρα · αγώνισμα · σειρά» → «KSW2;αγώνας;σειρά;ημέρα;τίτλος»
 *      (ο τίτλος σε base64url: η ετικέτα μόνο με λατινικούς χαρακτήρες). Η συντόμευση φτιάχνει από αυτό την ετικέτα QR στη Συλλογή
 *      πριν από το βίντεο, και το Kinovea (2.43.0, Αρχείο › Βίντεο κινητού με σειρές) βρίσκει τη σειρά του βίντεο.
 *      Μόνο το πρόγραμμα (σειρές, ώρες), χωρίς ονόματα αθλητών· 5 λεπτά στο cache (swimHeats_).
 *      2.29.1: το iPhone δεν κρατά τη σειρά ενός λεξικού, οπότε το heats.list δίνει τις γραμμές με τη σειρά της ώρας (η «Σειρά» δείχνει
 *      αυτή τη λίστα και παίρνει τον κωδικό από το λεξικό)· κάθε γραμμή λέει πρώτα «ώρα · σειρά · αγώνισμα» (το iPhone κόβει τις
 *      μεγάλες γραμμές) και η γραμμή «⚠ Καμία σειρά…» ξαναφέρνει τη λίστα.
 *      2.29.2: το meets δίνει τις σειρές ανά αγώνα (η «Σειρές» ρωτά «Ποιος αγώνας;» και κρατά μόνο αυτόν), γιατί σε μέρα με πολλούς
 *      αγώνες οι σειρές όλων έβγαιναν μαζί· το heats τώρα κατά αγώνα.
 *      2.29.3: κάθε αγώνας του meets ως κείμενο JSON: το iPhone έδειχνε τα λεξικά των αγώνων με τα περιεχόμενά τους, όχι με τα
 *      ονόματά τους.
 *      2.29.4: στο «Ποιος αγώνας;» το κομμάτι του ονόματος που ξεχωρίζει δύο αγώνες με την ίδια αρχή, και από κάτω «N σειρές · ώρες».
 * 2.30.0 (με το Kinovea 2.44.0): οι ζώνες ΔΑΚ (ELITE / ΥΨΗΛΟ / ΜΕΤΡΙΟ / ΧΑΜΗΛΟ) του στροφόμετρου από τις αναλύσεις μας, ανά φύλο, στυλ,
 *      απόσταση και πισίνα: ELITE ως το καλύτερο 10% του μέσου ΔΑΚ, ΥΨΗΛΟ ως το 25%, ΜΕΤΡΙΟ ως το 75%, από 10 αναλύσεις και πάνω.
 *      Το φύλλο «Ζώνες ΔΑΚ» (στο αρχείο των αναφορών) ενημερώνεται σε κάθε αποθήκευση ανάλυσης και στην καταχώριση της βιβλιοθήκης·
 *      το μενού «Ζώνες ΔΑΚ» τις ξαναβγάζει όλες από το ευρετήριο· με «Χειροκίνητα» μια γραμμή κρατά τα όριά της. Το Kinovea τις παίρνει
 *      με τις αναλύσεις του αγωνίσματος (analyses: dakZones) και τις στέλνει πίσω με τον αγώνα (race.dakZones): ίδιες στο βίντεο και
 *      στο PDF. Δεν μετρούν προπονήσεις, DQ, ομαδικά, σκέλη ομαδικών και οι αγώνες του παλιού Excel με χεριές ανά 50.
 * 2.31.0: το στροφόμετρο του ΔΑΚ και στο PDF (SwimReportV2, η μακέτα «Στο PDF»): στη σελίδα 1 η κάρτα του ΔΑΚ γίνεται ένα σκούρο κουτί
 *      που κρέμεται από την κεφαλίδα, ανάμεσα στο ΑΡ και στη φάση, με τον δακτύλιο του βίντεο (οι ζώνες που ήρθαν με τον αγώνα, ο μέσος
 *      ΔΑΚ, τα σημάδια του ΑΡ και της αναφοράς), τη ζώνη και το ΑΡ και την αναφορά από κάτω· στη σελίδα του ΔΑΚ η ζώνη και τα όρια.
 *      Οι ζώνες μετρούν μόνο ΔΑΚ από 5 ως 40 (SWIM_DAK_VALID): πιο έξω δεν γίνεται σε κολύμβηση, είναι λάθος της ανάλυσης (μια μισή ανάλυση,
 *      με σημεία που απέχουν λίγο και χωρίς χεριές, δίνει ΔΑΚ κάτω από 1 και κατεβάζει το ELITE του αγωνίσματος). Το φύλλο «Ζώνες ΔΑΚ» τις
 *      γράφει στη σημείωση του κελιού «Αναλύσεις», με το Race ID τους.
 * 2.32.0 (με το Kinovea 2.46.0): σε ομαδικό κάθε σκέλος ξεκινά από την επαφή του προηγούμενου (ο επίσημος χρόνος όπου υπάρχει), όπως
 *      ο αγώνας από το σήμα: η αλλαγή (επαφή → πόδια), η είσοδος του κεφαλιού (E, με την πτήση από τα πόδια και την απόσταση από τον
 *      τοίχο της αλλαγής, relayExchanges: entry, entryDist), οι δελφινισμοί και η έξοδος, με τους χρόνους τους από την επαφή. Στο PDF
 *      (SwimReportV2) κάθε αλλαγή έχει τη δική της σελίδα, με τα δύο καρέ του βίντεο σε όλο το πλάτος (η μακέτα «μία αλλαγή ανά
 *      σελίδα»)· η σελίδα «Οι αλλαγές της σκυτάλης» κρατά τους κολυμβητές και τις τρεις αλλαγές με τους αριθμούς τους.
 * 2.33.0 (με το Kinovea 2.47.0): οι ζώνες ΔΑΚ κάθε σκέλους ομαδικού, από το ατομικό αγώνισμα του σκέλους (το στυλ του, η απόσταση του
 *      σκέλους, ίδια πισίνα, το φύλο του κολυμβητή ή της ομάδας): το Kinovea τις παίρνει με τις αναλύσεις (analyses: legDakZones) και τις
 *      στέλνει πίσω με τον αγώνα (race.legDakZones), ίδιες στο στροφόμετρο του βίντεο και στο PDF. Στο PDF (SwimReportV2) η σελίδα 1 του
 *      ομαδικού έχει τα τέσσερα στροφόμετρα των κολυμβητών κάτω από την κεφαλίδα και η σελίδα του ΔΑΚ τη ζώνη κάθε σκέλους· οι διαφάνειες
 *      του βίντεο και τα posts αναλύουν κάθε σκέλος σαν δικό του αγώνα (από την επαφή του προηγούμενου), με κάθε αλλαγή και τα δύο καρέ της.
 * 2.34.0 (με το Kinovea 2.48.0): η αναφορά της 2ης έκδοσης (σελίδες, σύντομη, διαφάνειες, posts) και στα αγγλικά, στη γλώσσα του
 *      αιτήματος (ως την 2.33.0 ένα αίτημα στα αγγλικά έβγαινε με το PDF του φύλλου).
 * 2.35.0: στις λωρίδες της εκκίνησης και της στροφής (σελίδες, διαφάνειες, posts) οι ετικέτες των στιγμών δεν πέφτουν η μία πάνω στην
 *      άλλη: μια έξοδος κοντά στα 15 μ. έγραφε την ετικέτα της πάνω σε εκείνη των 15 μ. Η ετικέτα που δεν χωρά πάει όσο χρειάζεται
 *      στο πλάι (οι άκρες μένουν στις στιγμές τους)· το όνομα μιας φάσης που δεν χωρά στο κουτί της δεν γράφεται. Στη σελίδα 1:
 *      «Κάθε δείκτης δίπλα στο ατομικό ρεκόρ (ΑΡ) και στην αναφορά» (ήταν «δίπλα στο το ατομικό ρεκόρ (ΑΡ) και την αναφορά»).
 *      Στο ύπτιο η πρώτη στιγμή της εκκίνησης «Ώθηση» (λωρίδα, φάσεις, διαφάνειες, posts), όπως ο πίνακας («Ώθηση από τον τοίχο»).
 * 2.35.1 (με το Kinovea 2.48.1): χωρίς την κάρτα σύνοψης του βίντεο στην πρώτη σελίδα του PDF του φύλλου (δεν τη θέλουμε πια): μια
 *      εικόνα «summary» που στέλνει ένα Kinovea πριν από την 2.48.1 δεν κρατιέται· οι πίνακες ξεκινούν πάλι στη γραμμή 12.
 * 2.36.0 (με το Kinovea 2.49.0, μόνο οι πισίνες των γιαρδών): το «15» κάθε μήκους μετριέται στο σημάδι των 15 μ., στα 16.4 yd (ο
 *      αναλυτής: «τα 15 στις γιάρδες είναι όντως στα 15 μέτρα»· race.mark15 = 15 ÷ 0.9144). Οι αποστάσεις και οι ταχύτητες από αυτό
 *      (swimPos_: 0–16.4, 16.4–20, ο ΔΑΚ από τα 16.4 ως τον τοίχο), οι ετικέτες «16.4 yd» στο φύλλο, στο PDF, στις διαφάνειες και στα
 *      posts (swimDLabel_, swimMark15Text_). Η συχνότητα της καθαρής κολύμβησης από όλους τους κύκλους του μήκους, από τον τοίχο (ή το
 *      σήμα) ως τον επόμενο (τα 16.4–20 yd έχουν μόνο 1–2 χεριές), όσο ο αναλυτής δεν διόρθωσε τις χεριές του τμήματος· το μήκος κύκλου
 *      ταχύτητα × 60 ÷ συχνότητα. Οι πισίνες των μέτρων και ένας αγώνας σε γιάρδες χωρίς mark15 (πριν από το Kinovea 2.49.0) όπως πριν.
 * 2.37.0 (με το Kinovea 2.50.0): η διαφάνεια «Ο αγώνας με μια ματιά», 2η στις διαφάνειες του βίντεο (και της σύντομης ανάλυσης) και 2η
 *      ανάρτηση για το Instagram (ο αναλυτής: «μια διαφάνεια … θα έχει όλα τα στοιχεία του αγώνα»): ο τελικός χρόνος, ο ΔΑΚ, ο ρυθμός, η
 *      εκκίνηση, οι στροφές και ο τερματισμός σε κάρτες· ο αγώνας ανά 50άρι (ανά τμήμα στο 50άρι, ανά 25άρι στο 100άρι, ανά 100/200 στα
 *      μεγάλα) με ενδιάμεσο, σύνολο, ρυθμό (η διαφορά από τον μ.ο. των 50άρι), ταχύτητα, χεριές, συχνότητα, μήκος κύκλου και ΔΑΚ· η
 *      ταχύτητα όλης της κούρσας σε γράφημα. Οι αριθμοί του αγώνα μόνο, οι ίδιοι με του PDF· στο βίντεο 8″ (data-seconds, Kinovea 2.50.0·
 *      ένα παλιότερο Kinovea τη δείχνει 3″). Στις σκυταλοδρομίες όπως πριν. Ο τύπος του ρυθμού από ένα σημείο για τη σελίδα, τη
 *      διαφάνεια του ρυθμού και τη νέα (paceOf). Οι σελίδες του PDF ίδιες.
 * 2.38.0: ποιος είναι η αναφορά και από ποιον αγώνα το ΑΡ (ο αναλυτής: «να φαίνεται κάπου από ποιον αθλητή αναφορά την διοργάνωση και
 *      από το ατομικό ρεκόρ … από ποια διοργάνωση με ημερομηνία», «πιο μεγάλα και πιο έντονα»): το ΑΡ με τη διοργάνωση και την ημερομηνία
 *      της ανάλυσής του· η αναφορά με τον αθλητή, τη διοργάνωση και την ημερομηνία της ανάλυσης από την οποία έγινε (raceId στο
 *      ευρετήριο: swimRefWho_), αλλιώς με το όνομα και την «Πηγή / σημειώσεις» του φύλλου «Elite αναφορές». Στις διαφάνειες του βίντεο που
 *      συγκρίνουν, κάτω, σε δύο μεγάλες γραμμές με τη γραμμή καθενός στα γραφήματα (όχι στη διαφάνεια «με μια ματιά», στα σκέλη και στις
 *      αλλαγές της σκυτάλης, στα posts)· στο PDF ψηλά στην 1η σελίδα, στο υπόμνημα των δεικτών (στη θέση της μικρής γραμμής κάτω από τον
 *      πίνακα), και κάτω σε κάθε άλλη σελίδα, σκούρα και έντονα, στο μεγαλύτερο μέγεθος που χωράει. Ένα πολύ μεγάλο όνομα κόβεται (…) στο
 *      τέλος της διοργάνωσης· ο αθλητής και η ημερομηνία ποτέ. Χωρίς ΑΡ και αναφορά όπως πριν. Τα νούμερα ίδια.
 */

var SWIM_VERSION = '2.38.0';
var SWIM_APP_ID = 'kinovea-swim';
var SWIM_INDEX_SHEET = 'Αγώνες';
var SWIM_SUMMARY_SHEET = 'Αναλύσεις Αγώνων';
var SWIM_ATHLETES_SHEET = 'Στοιχεία Αθλητών/τριων';

/**
 * Οι διεθνείς αθλητές (2.7.6): ένας μοναδικός κωδικός ο καθένας, WA και ο κωδικός του στη World Aquatics, αλλιώς X-<ΧΩΡΑ>-<αύξων>,
 * σε δικό τους φύλλο (το μητρώο της ΚΟΕ μένει όπως είναι). Οι άλλες γραφές των ονομάτων των αθλητών του μητρώου (π.χ. με λατινικά σε
 * αποτελέσματα του εξωτερικού) σε δικό τους φύλλο.
 */
var SWIM_INTL_SHEET = 'Διεθνείς αθλητές';
var SWIM_INTL_HEADERS = ['Κωδικός', 'Ονοματεπώνυμο', 'Χώρα', 'Φύλο', 'Έτος γέννησης', 'Σωματείο', 'Κωδικός World Aquatics', 'Άλλες γραφές', 'Καταχώρηση'];
var SWIM_ALIAS_SHEET = 'Άλλες γραφές ονομάτων';
var SWIM_ALIAS_HEADERS = ['Αριθμός μητρώου', 'Όνομα όπως γράφεται', 'Καταχώρηση'];
var SWIM_REPORTS_TITLE = 'Αναλύσεις Αγώνων Κολύμβησης (Kinovea)';
var SWIM_REPORT_FOLDER = 'Swim Race Reports';

/**
 * (2.9.5) Ο ΔΑΚ κάθε 50άρι, όχι μόνο ο μέσος όρος του: στη στήλη L των χρόνων (στη θέση της «Μέση ταχύτητα από εκκίνηση»)
 * στη γραμμή όπου τελειώνει κάθε 50άρι, κάτω από το πλακίδιο του ΔΑΚ και στην πρώτη σελίδα του PDF («Με μια ματιά»).
 */
var SWIM_DAK50 = true;

/**
 * (2.30.0) Οι ζώνες ΔΑΚ (φύλλο «Ζώνες ΔΑΚ») ενημερώνονται σε κάθε αποθήκευση ανάλυσης και στην καταχώριση της βιβλιοθήκης (false: όπως
 * πριν, για τις συγκρίσεις με τις παλιές εκδόσεις στα tests).
 */
var SWIM_DAK_ZONES = true;

/**
 * (2.9.5) Τα γραφήματα του PDF: τα γραφήματα του Google (όσα δεν έχουν εικόνα του Kinovea για τις τιμές τους) χωρίς τις τιμές
 * πάνω στις σειρές (με αυτές το Google, στο PDF και στην εικόνα του γραφήματος, σχεδίαζε μόνο τον τίτλο), με τα δεδομένα τους
 * και από κρυμμένες γραμμές· ένα γράφημα χωρίς καμία τιμή δεν μπαίνει· όσα έχουν εικόνα του Kinovea για παλιότερες τιμές τα
 * ζητά ξανά από το Kinovea μία φορά πριν από το PDF.
 */
var SWIM_PDF_CHARTS = true;

/**
 * (2.15.0) Η υποβρύχια ταχύτητα των στροφών (πίνακας «Στροφές») όπως τη μετρά το Kinovea: (απόσταση εξόδου − μήκος σώματος) /
 * (έξοδος − αποκόλληση). false: η στήλη όπως πριν (μέτρα κάτω από το νερό / χρόνος από τον τοίχο), μόνο για τη σύγκριση του test_lang.
 */
var SWIM_TURN_UW_SPEED = true;

/**
 * (2.15.0, έλεγχος εγκυρότητας) Τιμές μόνο όπου μετρήθηκαν: ο υποβρύχιος χρόνος των στροφών μόνο από την αποκόλληση (B − F), οι
 * δελφινισμοί μόνο έως την έξοδο που μαρκαρίστηκε (κανένας = κενό, όχι 0), τα κελιά τιμών που δεν υπάρχουν πια σβήνονται (αλλιώς
 * έμεναν οι παλιές, π.χ. όταν διαγράφεται ένα σημάδι του πιλότου), οι αποστάσεις που εκτιμήθηκαν από τους χρόνους γράφονται με ≈ και
 * δεν δίνουν ταχύτητα, η πτήση από την αποδέσμευση του βίντεο. false: όπως πριν, μόνο για τη σύγκριση του test_lang.
 */
var SWIM_STRICT_VALUES = true;

/** Μέτρα ανά γιάρδα (πισίνες 25yd). */
var SWIM_YARD = 0.9144;

/** Γραμματοσειρά και χρώματα των report (μοντέρνο, φωτεινό στυλ που τυπώνεται καλά). */
var SWIM_FONT = 'Roboto';
var SWIM_COLORS = {
  title: '#0B111A',       // σκούρα μπάντα τίτλου, τίτλοι (όπως οι κάρτες του βίντεο)
  titleText: '#FFFFFF',
  subText: '#8CA0B6',
  accent: '#00C8FF',      // γραμμή κάτω από τον τίτλο (το κυανό του βίντεο)
  accentDark: '#123B5C',  // τίτλοι στιγμιοτύπων
  section: '#14243A',     // επικεφαλίδες ενοτήτων
  sectionText: '#FFFFFF',
  header: '#E8EEF5',      // κεφαλίδες πινάκων
  headerText: '#2B3F55',
  label: '#F1F5F9',
  formula: '#F7F9FB',     // τύποι
  auto: '#E6F4FB',        // αυτόματα από το Kinovea
  input: '#FFFFFF',       // πληκτρολόγηση
  kpi: '#F3F6FA',
  kpiDak: '#FFF3E0',      // ΔΑΚ
  dakText: '#E65100',
  phase: '#FCE9D6',       // τμήματα εκκίνησης / στροφής / τερματισμού
  border: '#D3DCE6',
  text: '#1F2D3D',
  dim: '#5B6B7B',
  athlete: '#1565C0',     // σειρές γραφημάτων
  pb: '#90A4AE',
  elite: '#F9A825',
  eliteText: '#B26A00',
  sr: '#00897B',
  dps: '#8E24AA',
  dak: '#EF6C00',
  swolf: '#5C6BC0'
};

/**
 * Τα χρώματα των σειρών στα γραφήματα, όπως στα γραφικά του βίντεο: ο αθλητής πορτοκαλί-κίτρινος, η αναφορά (elite) κυανή,
 * η συχνότητα πράσινη (πιο σκούρα από το βίντεο, για λευκό φόντο).
 */
var SWIM_CHART_COLORS = {};
SWIM_CHART_COLORS[SWIM_COLORS.athlete] = '#F2A900';
SWIM_CHART_COLORS[SWIM_COLORS.pb] = '#8CA0B6';
SWIM_CHART_COLORS[SWIM_COLORS.elite] = '#00A8DB';
SWIM_CHART_COLORS[SWIM_COLORS.sr] = '#1FAF7A';
SWIM_CHART_COLORS[SWIM_COLORS.dps] = '#8E5CF6';
SWIM_CHART_COLORS[SWIM_COLORS.dak] = '#F2711C';
SWIM_CHART_COLORS[SWIM_COLORS.swolf] = '#5C6BC0';

function swimChartColor_(c) {
  return SWIM_CHART_COLORS[c] || c;
}

var SWIM_IM_ORDER = ['fly', 'bk', 'br', 'fs'];
var SWIM_MEDLEY_RELAY_ORDER = ['bk', 'br', 'fly', 'fs'];
var SWIM_STYLE_LABELS = { fs: 'fs', bk: 'bk', br: 'br', fly: 'fly', im: 'medley' };

// ---------------------------------------------------------------------------------------------
// Web app – σημεία εισόδου (τα doGet/doPost/onOpen βρίσκονται στο SwimWebApp.gs ή στον δικό σου κώδικα)
// ---------------------------------------------------------------------------------------------

function swimDoGet(e) {
  return swimJson_({ ok: true, app: SWIM_APP_ID, version: SWIM_VERSION });
}

function swimDoPost(e) {
  var req = swimParseRequest_(e);
  if (!req) return swimJson_({ ok: false, error: 'Μη έγκυρο αίτημα (όχι JSON).' });
  return swimHandle_(req);
}

/**
 * Για project που έχει ήδη δικό του doPost: βάλε στην αρχή του
 *   var swimResponse = swimTryHandlePost(e); if (swimResponse) return swimResponse;
 * Επιστρέφει null όταν το αίτημα δεν είναι από το Kinovea, οπότε ο υπόλοιπος κώδικας τρέχει κανονικά.
 */
function swimTryHandlePost(e) {
  var req = swimParseRequest_(e);
  if (!req || req.app !== SWIM_APP_ID) return null;
  return swimHandle_(req);
}

function swimParseRequest_(e) {
  try {
    var text = e && e.postData ? e.postData.contents : '';
    if (!text) return null;
    var req = JSON.parse(text);
    return req && typeof req === 'object' ? req : null;
  } catch (err) {
    return null;
  }
}

function swimHandle_(req) {
  // Η γλώσσα του report και των μηνυμάτων προς το Kinovea (2.7.7): μόνο για αυτό το αίτημα· μετά ξανά ελληνικά (μενού).
  SWIM_LANG_ = swimLangOf_(req);
  // Κάθε αίτημα ανοίγει ξανά τα αρχεία (όπως κάθε εκτέλεση του Apps Script).
  SWIM_DATA_OPEN_ = null;
  SWIM_REPORTS_OPEN_ = null;
  try {
    return swimHandleRequest_(req);
  } finally {
    SWIM_LANG_ = 'el';
  }
}

function swimHandleRequest_(req) {
  var token = swimGetToken_();
  if (!token || String(req.token || '') !== token)
    return swimJson_({ ok: false, error: swimT_('Λάθος token. Αντέγραψε ξανά το token από το μενού Swim Analysis → Στοιχεία σύνδεσης.') });

  var action = String(req.action || 'update');
  var fail = function (err) { return swimJson_(swimErrorAnswer_(err, false)); };
  // (2.16.6) Πόσο κράτησε κάθε κομμάτι (ms): το Kinovea το γράφει στο μήνυμα του PDF.
  var started = Date.now();

  // Ενέργειες που μόνο διαβάζουν ή γράφουν μόνο στο Drive: χωρίς κλείδωμα, ώστε να μην περιμένουν τις ενημερώσεις.
  var unlocked = {
    athletes: function () {
      var list = swimAthletes_();
      return { ok: true, version: SWIM_VERSION, sheet: list.sheet, athletes: list.athletes };
    },
    analyses: function () {
      var q = req.query || {};
      // 2.17.0: της τεχνικής ανάλυσης: οι αναλύσεις τεχνικής του αθλητή (ίδιο στυλ και πισίνα) και οι elite αναλύσεις τεχνικής.
      if (q.tech) return { ok: true, version: SWIM_VERSION, analyses: swimTechAnalysesFor_(q), techElites: swimTechElites_(q.style) };
      var out = { ok: true, version: SWIM_VERSION, analyses: swimAnalysesFor_(q) };
      // 2.8.0: και οι αναλύσεις άλλων αθλητών του αγωνίσματος, για σύγκριση στο βίντεο (με τους χρόνους τους).
      if (q.others) out.others = swimEventAnalyses_(q);
      // 2.30.0: οι ζώνες ΔΑΚ του αγωνίσματος (το στροφόμετρο του βίντεο)· null όταν το αγώνισμα δεν έχει (ή δεν υπάρχει το φύλλο). Και
      // το PB όπως το βρίσκει το PDF («auto»: ο καλύτερος χρόνος ως την ημέρα του αγώνα) με τον μέσο ΔΑΚ του.
      if (q.others && SWIM_DAK_ZONES) {
        try { out.dakZones = swimDakZonesFor_(q); } catch (e) { out.dakZones = null; }
        out.pbAuto = swimDakAutoPb_(q, out.analyses);
        // 2.33.0: ομαδικό τεσσάρων σκελών: οι ζώνες του ατομικού αγωνίσματος κάθε σκέλους (null όπου δεν βγαίνουν).
        if (q.relay) {
          try { out.legDakZones = swimDakLegZones_(q); } catch (e) { out.legDakZones = null; }
        }
      }
      return out;
    },
    benchmarks: function () { return { ok: true, version: SWIM_VERSION, levels: SWIM_BENCH_LEVELS, benchmarks: swimBenchmarks_() }; },
    eliteFrames: function () { return { ok: true, version: SWIM_VERSION, sheet: SWIM_ELITE_SHEET, frames: swimEliteFrames_() }; },
    getImage: function () { return swimGetImage_(req); },
    learningPull: function () { return swimLearningPull_(req); },
    // 2.16.5: η μάθηση της τεχνικής ανάλυσης (ίδια μορφή, δικό της φύλλο).
    techLearningPull: function () { return swimLearningPull_(req, SWIM_TECH_LEARNING_SHEET); },
    image: function () { return swimSaveSnapshot_(req); },
    images: function () { return swimSaveImages_(req); },
    // 2.29.0: οι σειρές της ημέρας από τα live της ΚΟΕ, για τη συντόμευση «Σειρά» του iPhone.
    heats: function () { return swimHeats_(req); }
  };
  if (Object.prototype.hasOwnProperty.call(unlocked, action)) {
    try { return swimJson_(unlocked[action]()); } catch (err) { return fail(err); }
  }

  var lock = LockService.getScriptLock();
  try {
    lock.waitLock(25000);
  } catch (err) {
    return swimJson_({ ok: false, error: swimT_('Το φύλλο είναι απασχολημένο, θα ξαναπροσπαθήσει.'), retry: true });
  }
  var locked = Date.now();

  try {
    if (action === 'ping') {
      var data = swimDataSpreadsheet_();
      var reports = swimReportsSpreadsheet_();
      return swimJson_({ ok: true, version: SWIM_VERSION, spreadsheet: data.getName(), reports: reports.getName(), url: reports.getUrl() });
    }

    if (action === 'references') {
      var refs = swimReferences_();
      return swimJson_({ ok: true, version: SWIM_VERSION, sheet: SWIM_REFERENCES_SHEET, references: refs.references, skipped: refs.skipped });
    }

    if (action === 'saveReference') {
      return swimJson_(swimSaveReference_(req.reference));
    }

    if (action === 'saveEliteFrame') {
      return swimJson_(swimSaveEliteFrame_(req));
    }

    if (action === 'saveTechElite') {
      return swimJson_(swimSaveTechElite_(req));
    }

    if (action === 'addAthlete') {
      return swimJson_(swimAddAthlete_(req));
    }

    if (action === 'addAlias') {
      return swimJson_(swimAddAlias_(req));
    }

    if (action === 'learningPush') {
      return swimJson_(swimLearningPush_(req));
    }

    if (action === 'techLearningPush') {
      return swimJson_(swimLearningPush_(req, SWIM_TECH_LEARNING_SHEET));
    }

    if (action === 'pdfStore') {
      // 2.22.0: το PDF της 2ης έκδοσης, όπως το τύπωσε το Kinovea από τις σελίδες του (v2), στο Drive, στη σύνοψη και στο KOE App.
      var stored = swimStorePdfV2_(req);
      stored.timings = { lock: locked - started, total: Date.now() - started };
      return swimJson_(stored);
    }

    if (action === 'update' || action === 'pdf') {
      // drawCharts: το Kinovea σχεδιάζει τα γραφήματα του PDF με τα γραφικά του βίντεο. Όσα δεν έχουν ακόμη εικόνα για τις
      // τρέχουσες τιμές τους επιστρέφονται (τιμές και ρυθμίσεις) χωρίς PDF· το Kinovea τα ανεβάζει και ζητά ξανά το PDF.
      var drawCharts = !!req.drawCharts;
      // 2.22.0: το report της 2ης έκδοσης (v2): το φύλλο όπως πάντα, και αντί για το PDF του φύλλου οι σελίδες του (HTML), που τις
      // τυπώνει το Kinovea και τις στέλνει πίσω ('pdfStore'). Χωρίς το αρχείο SwimReportV2 στο project: το PDF του φύλλου.
      // 2.34.0: και στα αγγλικά (οι σελίδες, οι διαφάνειες και τα posts στη γλώσσα του αιτήματος· ως την 2.33.0 μόνο ελληνικά, και
      // ένα report στα αγγλικά έβγαινε με το PDF του φύλλου).
      var v2 = action === 'pdf' && req.v2 === true && typeof SwimV2 !== 'undefined';
      var result = swimUpsertRace_(req.race, { parts: swimPdfParts_(req), pdf: action === 'pdf' && !v2 });
      var reported = Date.now();
      var steps = result.steps;
      delete result.steps;
      var timings = function (extra) {
        var t = { lock: locked - started, report: reported - locked, rebuilt: !!result.rebuilt };
        if (steps) t.steps = steps;
        Object.keys(extra || {}).forEach(function (k) { t[k] = extra[k]; });
        t.total = Date.now() - started;
        try { console.log('swim ' + action + ' ' + JSON.stringify(t)); } catch (e) { /* χωρίς καταγραφή */ }
        return t;
      };
      var chartData = result.charts;
      delete result.charts;
      // Το Kinovea ζήτησε τη 2η έκδοση και το project δεν έχει το αρχείο SwimReportV2: το λέει (το PDF του φύλλου, όπως πριν).
      if (action === 'pdf' && req.v2 === true && typeof SwimV2 === 'undefined' && (req.race || {}).kind !== 'training') result.v2Missing = true;
      if (v2 && result.v2src && result.v2src.race.kind !== 'training') {
        try {
          result.v2 = swimV2Pages_(result.v2src, swimPdfParts_(req), req.slides === true);
          result.timings = timings({ v2: Date.now() - reported });
          return swimJson_(result);
        } catch (err) {
          // Οι σελίδες δεν έγιναν: το PDF του φύλλου, όπως πριν (το Kinovea λέει γιατί).
          result.v2Error = String(err && err.message ? err.message : err);
          try { console.log('swim v2 ' + (err && err.stack ? err.stack : result.v2Error)); } catch (e) { /* χωρίς καταγραφή */ }
        }
      }
      if (drawCharts && result.chartsMissing.length) {
        result.charts = chartData.filter(function (c) { return result.chartsMissing.indexOf(c.key) >= 0; });
        if (action === 'pdf') {
          result.needCharts = true;
          result.timings = timings();
          return swimJson_(result);
        }
      } else if (action === 'pdf' && (result.chartsStale || []).length && swimChartsAgain_(result.raceId)) {
        // 2.9.5: το PDF μετά το ανέβασμα των γραφημάτων (χωρίς drawCharts) βρήκε εικόνες για τιμές που άλλαξαν στο μεταξύ: το
        // Kinovea τις ξανασχεδιάζει (μία φορά) αντί να μπουν στο PDF γραφήματα του Google.
        result.charts = chartData.filter(function (c) { return result.chartsStale.indexOf(c.key) >= 0; });
        result.needCharts = true;
        result.timings = timings();
        return swimJson_(result);
      }
      if (action === 'pdf') {
        var ss = swimReportsSpreadsheet_();
        var pdfs = swimExportPdfs_(ss, result);
        var exported = Date.now();
        result.pdf = pdfs.pdf;
        // 2.12.0: η σύντομη ανάλυση σε δικό της αρχείο (με «σε δύο αρχεία»).
        if (pdfs.short) result.pdfShort = pdfs.short;
        if (pdfs.shortFailed) result.pdfShortFailed = true;
        swimSetSummaryPdf_(result.raceId, result.pdf.url);
        // 2.10.0: το PDF και στο «Αρχεία Αθλητών/τριων» του KOE App (εκτός αν το Kinovea ζητά archive: false), και για το πακέτο
        // αποστολής του Kinovea το ίδιο το PDF (pdfData) και τα email των προπονητών του αθλητή (coaches).
        var athleteRec = swimRegistryRecordSafe_(req.race);
        if (req.archive !== false) result.archive = swimArchiveRaceReport_(req.race, result.pdf, result.pdf.blob);
        if (req.coaches) result.coaches = swimRaceCoaches_(req.race, athleteRec);
        if (req.pdfData && result.pdf.blob) result.pdf.data = Utilities.base64Encode(result.pdf.blob.getBytes());
        if (req.pdfData && result.pdfShort && result.pdfShort.blob) result.pdfShort.data = Utilities.base64Encode(result.pdfShort.blob.getBytes());
        result.timings = timings({ pdf: exported - reported, archive: Date.now() - exported });
      } else {
        result.timings = timings();
      }
      return swimJson_(result);
    }

    // Ελληνικά και στα δύο: το Kinovea αναγνωρίζει το «Άγνωστη ενέργεια» (παλιότερο script).
    return swimJson_({ ok: false, error: 'Άγνωστη ενέργεια: ' + action });
  } catch (err) {
    return swimJson_(swimErrorAnswer_(err, true));
  } finally {
    // Οι αλλαγές γράφονται πριν αφεθεί το κλείδωμα: το επόμενο αίτημα (π.χ. ένας ακόμη διεθνής αθλητής) τις βλέπει (2.7.6).
    try { SpreadsheetApp.flush(); } catch (e) { /* τίποτα να γραφτεί */ }
    lock.releaseLock();
  }
}

/** Η απάντηση ενός σφάλματος: retry όταν το Kinovea πρέπει να ξαναδοκιμάσει μόνο του (2.16.2: το Google Sheet δεν άνοιξε). */
function swimErrorAnswer_(err, stack) {
  var out = { ok: false, error: String(err && err.message ? err.message : err) };
  if (stack) out.stack = String(err && err.stack ? err.stack : '');
  if (err && err.swimRetry) out.retry = true;
  return out;
}

function swimJson_(obj) {
  return ContentService.createTextOutput(JSON.stringify(obj)).setMimeType(ContentService.MimeType.JSON);
}

function swimProps_() {
  return PropertiesService.getScriptProperties();
}

function swimGetToken_() {
  return swimProps_().getProperty('SWIM_TOKEN');
}

/** Το κύριο αρχείο (π.χ. KOE App): λίστα αθλητών και πίνακας "Αναλύσεις Αγώνων". */
function swimDataSpreadsheet_() {
  var id = swimProps_().getProperty('SWIM_DATA_SPREADSHEET_ID');
  if (id) {
    if (SWIM_DATA_OPEN_ && SWIM_DATA_OPEN_.id === id) return SWIM_DATA_OPEN_.ss;
    var opened = swimTryOpen_(id);
    if (!opened.ss) throw swimRetryError_(swimT_('Το Google Sheet (KOE App) δεν άνοιξε αυτή τη στιγμή (το Google δεν απάντησε)· το Kinovea θα ξαναδοκιμάσει μόνο του.'), opened.error);
    SWIM_DATA_OPEN_ = { id: id, ss: opened.ss };
    return opened.ss;
  }
  var ss = SpreadsheetApp.getActiveSpreadsheet();
  if (ss) return ss;
  throw new Error(swimT_('Δεν βρέθηκε το Google Sheet. Τρέξε πρώτα τη συνάρτηση swimSetup από το Apps Script.'));
}

/**
 * (2.16.2) Πόσες φορές δοκιμάζει να ανοίξει ένα Google Sheet (με αναμονή ανάμεσα, σε ms) πριν από το μήνυμα: το Google καμιά φορά
 * δεν απαντά για λίγο, ειδικά σε μεγάλα αρχεία.
 */
var SWIM_OPEN_TRIES = 3;
var SWIM_OPEN_WAITS = [1000, 3000];

/** Τα αρχεία που άνοιξαν σε αυτή την εκτέλεση (ένα άνοιγμα το καθένα): { id, ss } ή null. */
var SWIM_DATA_OPEN_ = null;
var SWIM_REPORTS_OPEN_ = null;

/** Ένα Google Sheet με το id του, με ξαναδοκιμές: { ss } ή { ss: null, error } όταν δεν άνοιξε. */
function swimTryOpen_(id) {
  var error = '';
  for (var i = 0; i < SWIM_OPEN_TRIES; i++) {
    if (i > 0) Utilities.sleep(SWIM_OPEN_WAITS[Math.min(i - 1, SWIM_OPEN_WAITS.length - 1)]);
    try {
      return { ss: SpreadsheetApp.openById(id), error: '' };
    } catch (e) {
      error = String(e && e.message ? e.message : e);
    }
  }
  return { ss: null, error: error };
}

/** Σφάλμα για το οποίο το Kinovea ξαναδοκιμάζει μόνο του (retry στην απάντηση), με το μήνυμα του Google σε παρένθεση. */
function swimRetryError_(message, detail) {
  var text = String(detail || '').replace(/\s+/g, ' ').trim();
  var err = new Error(message + (text ? ' (' + (text.length > 160 ? text.substring(0, 160) + '…' : text) + ')' : ''));
  err.swimRetry = true;
  return err;
}

/**
 * Το spreadsheet των αναφορών (ένα φύλλο ανά αγώνα), το αρχείο της ρύθμισης SWIM_REPORTS_SPREADSHEET_ID.
 * Με το Script Property SWIM_REPORTS_MODE = same, οι αναφορές μπαίνουν στο κύριο αρχείο.
 *
 * 2.16.2: ποτέ δεύτερο αρχείο. Ως την 2.16.1 ένα άνοιγμα που αποτύγχανε (το Google δεν απάντησε για λίγο) έφτιαχνε νέο αρχείο με το
 * ίδιο όνομα και η ρύθμιση πήγαινε εκεί: οι επόμενες αναλύσεις χωριστά από τις παλιές. Τώρα: ξαναδοκιμές και, αν δεν ανοίξει, μήνυμα
 * (το Kinovea ξαναστέλνει μόνο του). Χωρίς ρύθμιση (πρώτη φορά, ή σβήστηκε): πρώτα ένα υπάρχον αρχείο με το όνομα των αναφορών (το
 * πρώτο που φτιάχτηκε, από όσα έχουν αναλύσεις) και μόνο αν δεν υπάρχει κανένα, νέο. Κάθε αλλαγή του αρχείου γράφεται στο SWIM_REPORTS_LOG.
 */
function swimReportsSpreadsheet_() {
  var props = swimProps_();
  if (props.getProperty('SWIM_REPORTS_MODE') === 'same') return swimDataSpreadsheet_();

  var id = props.getProperty('SWIM_REPORTS_SPREADSHEET_ID');
  if (id) {
    if (SWIM_REPORTS_OPEN_ && SWIM_REPORTS_OPEN_.id === id) return SWIM_REPORTS_OPEN_.ss;
    var opened = swimTryOpen_(id);
    if (!opened.ss) throw swimRetryError_(swimReportsUnopenedText_(id), opened.error);
    SWIM_REPORTS_OPEN_ = { id: id, ss: opened.ss };
    return opened.ss;
  }

  var found = swimReportsFiles_();
  if (found.unopened.length) throw swimRetryError_(swimT_('Το Google Sheet των αναλύσεων δεν άνοιξε αυτή τη στιγμή (το Google δεν απάντησε)· το Kinovea θα ξαναδοκιμάσει μόνο του.'), found.unopened[0].error);
  var ss = found.list.length ? found.list[0].ss : null;
  if (ss) {
    swimNoteReportsChange_('', ss.getId(), 'βρέθηκε στον Drive (' + found.list[0].count + ' αναλύσεις)');
  } else {
    ss = SpreadsheetApp.create(SWIM_REPORTS_TITLE);
    swimSetFormulaLocale_(ss);
    try { DriveApp.getFileById(ss.getId()).moveTo(swimReportFolder_()); } catch (e) { /* μένει στο My Drive */ }
    var first = ss.getSheets()[0];
    var index = swimIndexSheet_(ss);
    if (first.getSheetId() !== index.getSheetId()) ss.deleteSheet(first);
    swimNoteReportsChange_('', ss.getId(), 'νέο αρχείο');
  }
  props.setProperty('SWIM_REPORTS_SPREADSHEET_ID', ss.getId());
  SWIM_REPORTS_OPEN_ = { id: ss.getId(), ss: ss };
  return ss;
}

/**
 * (2.16.3) Οι τύποι του script γράφονται με «,» ανάμεσα στα ορίσματα (π.χ. =IF(A1="","",A1)). Σε αρχείο με ρυθμίσεις όπου οι τύποι
 * θέλουν «;» (π.χ. ελληνικές, με κόμμα στους δεκαδικούς) βγαίνουν #ERROR!. Ένα νέο αρχείο αναφορών παίρνει τις ρυθμίσεις του KOE App
 * όταν είναι αγγλικές, αλλιώς en_GB (ημερομηνίες ημέρα/μήνας/έτος), και τη ζώνη ώρας του script.
 */
function swimCommaLocale_(locale) {
  var loc = String(locale || '');
  return /^en([_-]|$)/i.test(loc) && !/^en[_-]ZA$/i.test(loc);
}

function swimFormulaLocale_() {
  var loc = '';
  try { loc = String(swimDataSpreadsheet_().getSpreadsheetLocale() || ''); } catch (e) { loc = ''; }
  return swimCommaLocale_(loc) ? loc : 'en_GB';
}

function swimSetFormulaLocale_(ss) {
  try { ss.setSpreadsheetLocale(swimFormulaLocale_()); } catch (e) { /* μένουν οι ρυθμίσεις του Google */ }
  try { ss.setSpreadsheetTimeZone(Session.getScriptTimeZone()); } catch (e2) { /* ίδια ζώνη */ }
}

/** Το μήνυμα όταν το αρχείο της ρύθμισης δεν ανοίγει: στον κάδο του Drive, αλλιώς το Google δεν απάντησε. */
function swimReportsUnopenedText_(id) {
  var trashed = false;
  try {
    var file = DriveApp.getFileById(id);
    trashed = !!(file && file.isTrashed && file.isTrashed());
  } catch (e) {
    trashed = false;
  }
  return trashed
    ? swimT_('Το Google Sheet των αναλύσεων είναι στον κάδο του Drive: επανέφερέ το (Drive → Κάδος → Επαναφορά) και το Kinovea θα ξαναδοκιμάσει μόνο του.')
    : swimT_('Το Google Sheet των αναλύσεων δεν άνοιξε αυτή τη στιγμή (το Google δεν απάντησε)· το Kinovea θα ξαναδοκιμάσει μόνο του.');
}

/**
 * Τα Google Sheet με το όνομα των αναφορών στον Drive (όχι στον κάδο): list [{ id, ss, file, count, ... }] με τη σειρά του
 * swimSortReportsFiles_ (πρώτο αυτό που μένει), unopened [{ id, error }] όσα δεν άνοιξαν αυτή τη στιγμή.
 */
function swimReportsFiles_() {
  var out = { list: [], unopened: [] }, seen = {};
  var files = DriveApp.getFilesByName(SWIM_REPORTS_TITLE);
  while (files.hasNext()) {
    var file = files.next();
    var id = file.getId();
    if (seen[id]) continue;
    seen[id] = true;
    try { if (file.isTrashed && file.isTrashed()) continue; } catch (e) { /* χωρίς κάδο: μετρά */ }
    try { if (file.getMimeType && file.getMimeType() !== 'application/vnd.google-apps.spreadsheet') continue; } catch (e2) { /* μετρά */ }
    var opened = swimTryOpen_(id);
    if (opened.ss) out.list.push(swimReportsFileInfo_(opened.ss, file));
    else out.unopened.push({ id: id, error: opened.error });
  }
  swimSortReportsFiles_(out.list);
  return out;
}

/**
 * Ποιο αρχείο μένει: το πρώτο που φτιάχτηκε (το αρχικό, με τις elite αναφορές, τα επίπεδα, τη βιβλιοθήκη και το Swim Analytics) από
 * όσα έχουν αναλύσεις· χωρίς ημερομηνία, αυτό με τις περισσότερες. Τα άδεια στο τέλος.
 */
function swimSortReportsFiles_(list) {
  list.sort(function (a, b) {
    var ea = a.count > 0 ? 0 : 1, eb = b.count > 0 ? 0 : 1;
    if (ea !== eb) return ea - eb;
    if (a.created && b.created && a.created !== b.created) return a.created - b.created;
    return b.count - a.count;
  });
  return list;
}

/** Τι έχει ένα αρχείο αναφορών: πόσες αναλύσεις (αγώνες, τεχνικές), από πότε ως πότε ενημερώθηκαν, πότε φτιάχτηκε. */
function swimReportsFileInfo_(ss, file) {
  var info = { id: ss.getId(), ss: ss, file: file || null, url: ss.getUrl(), name: ss.getName(), count: 0, races: 0, trainings: 0,
    noSheet: 0, first: '', last: '', created: 0, updated: 0, sheets: 0, locale: '' };
  try { info.sheets = ss.getSheets().length; } catch (e) { info.sheets = 0; }
  try { info.locale = String(ss.getSpreadsheetLocale() || ''); } catch (e4) { info.locale = ''; }
  try { if (file && file.getDateCreated) info.created = file.getDateCreated().getTime(); } catch (e2) { info.created = 0; }
  try { if (file && file.getLastUpdated) info.updated = file.getLastUpdated().getTime(); } catch (e3) { info.updated = 0; }
  var rows = swimIndexRows_(ss);
  Object.defineProperty(info, 'rows', { value: rows, enumerable: false });
  var lo = null, hi = null;
  rows.forEach(function (r) {
    info.count++;
    if (r.training) info.trainings++; else info.races++;
    if (!r.hasSheet) info.noSheet++;
    if (r.key && (!lo || r.key < lo.key)) lo = r;
    if (r.key && (!hi || r.key > hi.key)) hi = r;
  });
  info.first = lo ? lo.stamp : '';
  info.last = hi ? hi.stamp : '';
  return info;
}

/**
 * Οι γραμμές του ευρετηρίου ενός αρχείου αναφορών: [{ row, id, values, stamp (η «Ενημέρωση» όπως φαίνεται), key (αριθμός για
 * σύγκριση), hasSheet, training }].
 */
function swimIndexRows_(ss) {
  var index = ss.getSheetByName(SWIM_INDEX_SHEET);
  var last = index ? index.getLastRow() : 0;
  if (last < 2) return [];
  var values = index.getRange(2, 1, last - 1, SWIM_INDEX_HEADERS.length).getValues();
  // Η «Ενημέρωση» γράφεται ως κείμενο dd/MM/yyyy HH:mm και το Sheets τη κάνει ημερομηνία με τη σειρά της γλώσσας του αρχείου: όπως
  // φαίνεται, με την ίδια σειρά, διαβάζεται ξανά όπως γράφτηκε.
  var shown = index.getRange(2, SWIM_IDX.updated + 1, last - 1, 1).getDisplayValues();
  var out = [];
  values.forEach(function (row, i) {
    var id = String(row[SWIM_IDX.id] === null || row[SWIM_IDX.id] === undefined ? '' : row[SWIM_IDX.id]).trim();
    if (!id) return;
    var stamp = String(shown[i] ? shown[i][0] : '').trim();
    out.push({ row: i + 2, id: id, values: row, stamp: stamp, key: swimStampKey_(stamp),
      hasSheet: String(row[SWIM_IDX.sheetId] === null || row[SWIM_IDX.sheetId] === undefined ? '' : row[SWIM_IDX.sheetId]).trim() !== '',
      training: /^τεχνική /.test(String(row[SWIM_IDX.event] || '')) });
  });
  return out;
}

/**
 * Η «Ενημέρωση» όπως φαίνεται (d/M/yyyy H:mm[:ss] με / . ή -, ή yyyy-MM-dd H:mm, με π.μ./μ.μ. ή AM/PM) ως αριθμός yyyyMMddHHmm για
 * σύγκριση· 0 όταν δεν διαβάζεται.
 */
function swimStampKey_(text) {
  var s = String(text === null || text === undefined ? '' : text).trim();
  var y, mo, d;
  var m = /^(\d{1,2})[\/.\-](\d{1,2})[\/.\-](\d{4})(?:[\sT,]+(\d{1,2}):(\d{2}))?/.exec(s);
  if (m) {
    d = Number(m[1]); mo = Number(m[2]); y = Number(m[3]);
  } else {
    m = /^(\d{4})[\/.\-](\d{1,2})[\/.\-](\d{1,2})(?:[\sT,]+(\d{1,2}):(\d{2}))?/.exec(s);
    if (!m) return 0;
    y = Number(m[1]); mo = Number(m[2]); d = Number(m[3]);
  }
  var h = Number(m[4] || 0);
  if (/(PM|μ\.\s?μ\.)/i.test(s) && h < 12) h += 12;
  else if (/(AM|π\.\s?μ\.)/i.test(s) && h === 12) h = 0;
  return y * 1e8 + mo * 1e6 + d * 1e4 + h * 100 + Number(m[5] || 0);
}

/** Κάθε αλλαγή του αρχείου των αναφορών (από ποιο, σε ποιο, γιατί), στο Script Property SWIM_REPORTS_LOG: οι 20 τελευταίες. */
function swimNoteReportsChange_(from, to, why) {
  try {
    var props = swimProps_();
    var list = swimReportsLog_();
    list.push({ at: Utilities.formatDate(new Date(), Session.getScriptTimeZone(), 'dd/MM/yyyy HH:mm'), from: from || '', to: to || '', why: why || '' });
    props.setProperty('SWIM_REPORTS_LOG', JSON.stringify(list.slice(-20)));
  } catch (e) { /* μόνο για τον έλεγχο */ }
}

function swimReportsLog_() {
  try {
    var list = JSON.parse(swimProps_().getProperty('SWIM_REPORTS_LOG') || '[]');
    return Array.isArray(list) ? list : [];
  } catch (e) {
    return [];
  }
}

// ---------------------------------------------------------------------------------------------
// Γλώσσα του report (2.7.7): ελληνικά ή αγγλικά
//
// Το Kinovea στέλνει σε κάθε αίτημα lang: 'el' | 'en' (τα παλιότερα Kinovea χωρίς lang: ελληνικά). Στα αγγλικά βγαίνουν τα
// κείμενα του report, του PDF και των γραφημάτων και τα μηνύματα προς το Kinovea. Μένουν ελληνικά τα φύλλα δεδομένων και οι
// επικεφαλίδες τους, οι τιμές που γράφονται σε αυτά, τα ονόματα των φύλλων και των αρχείων, τα μενού και οι διάλογοι του
// φύλλου. Τα αγγλικά στο SWIM_EN_ (στο τέλος του αρχείου), με κλειδί το ελληνικό κείμενο.
// ---------------------------------------------------------------------------------------------

/** Η γλώσσα του αιτήματος που εκτελείται: 'en' ή 'el' (ελληνικά εκτός αιτήματος, π.χ. στα μενού). */
var SWIM_LANG_ = 'el';

/** 'en' όταν το αίτημα ζητά αγγλικά (lang, αλλιώς το lang του αγώνα), αλλιώς 'el'. */
function swimLangOf_(req) {
  var lang = req && req.lang !== undefined && req.lang !== null && req.lang !== '' ? req.lang
    : (req && req.race && typeof req.race === 'object' ? req.race.lang : '');
  return lang === 'en' ? 'en' : 'el';
}

/** fn() στη γλώσσα lang ('en', αλλιώς ελληνικά) και μετά στην προηγούμενη (το μενού: η γλώσσα του αγώνα όπως κρατήθηκε). */
function swimWithLang_(lang, fn) {
  var prev = SWIM_LANG_;
  SWIM_LANG_ = lang === 'en' ? 'en' : 'el';
  try {
    return fn();
  } finally {
    SWIM_LANG_ = prev;
  }
}

function swimHasEn_(el) {
  return Object.prototype.hasOwnProperty.call(SWIM_EN_, el);
}

/** Ένα κείμενο στη γλώσσα του report: τα αγγλικά του (SWIM_EN_), αλλιώς το ίδιο (και όταν δεν έχει αγγλικά). */
function swimT_(el) {
  return SWIM_LANG_ === 'en' && typeof el === 'string' && swimHasEn_(el) ? SWIM_EN_[el] : el;
}

/** Κείμενο με κενά {0}, {1}…: το πρότυπο στη γλώσσα του report με τις τιμές (στα ελληνικά όσο και πριν). */
function swimTF_(el) {
  var args = arguments;
  return swimT_(el).replace(/\{(\d+)\}/g, function (all, n) {
    var i = Number(n) + 1;
    return i < args.length ? String(args[i]) : all;
  });
}

/**
 * Μια τιμή που έρχεται από το Kinovea στα ελληνικά (στάδιο ή γεγονός στιγμιότυπου, γωνία, φάση, τιμή του τελικού, φάση του
 * αγώνα, φύλο) στη γλώσσα του report, όπως το SwimLang.Label του Kinovea: τα αγγλικά της, αλλιώς των λέξεων γύρω από τον
 * αριθμό της ("Στροφή 50μ." → "Turn 50m", "Εκκίνηση 2" → "Start 2"), αλλιώς η ίδια (π.χ. όνομα που έγραψε ο αναλυτής).
 * Με « · » (η ετικέτα του τελικού "OG2024 · 100μ. bk Ανδρών") κάθε κομμάτι χωριστά.
 */
function swimL_(v) {
  if (SWIM_LANG_ !== 'en' || typeof v !== 'string' || !v) return v;
  if (swimHasEn_(v)) return SWIM_EN_[v];
  if (v.indexOf(' · ') >= 0) return v.split(' · ').map(swimL_).join(' · ');
  var m = /^(\D*?)(\d+(?:[.,]\d+)?(?:–\d+)?)(μ\.|yd|m)?(.*)$/.exec(v);
  if (!m) return v;
  var pre = m[1] ? swimWords_(m[1]) : '', post = m[4] ? swimWords_(m[4]) : '';
  if (pre === null || post === null) return v;
  return pre + m[2] + (m[3] === 'μ.' ? 'm' : (m[3] || '')) + post;
}

/**
 * Τα αγγλικά λέξεων γύρω από έναν αριθμό, με τα κενά τους ("Στροφή " → "Turn ", " bk Ανδρών" → " bk Men"): κάθε λέξη με
 * ελληνικά γράμματα πρέπει να είναι γνωστή, αλλιώς null.
 */
function swimWords_(el) {
  if (swimHasEn_(el)) return SWIM_EN_[el];
  var t = el.trim();
  if (!t) return el;
  var en = swimHasEn_(t) ? SWIM_EN_[t] : null;
  if (en === null) {
    var words = t.split(' ').map(function (w) { return !/[Ͱ-Ͽ]/.test(w) ? w : (swimHasEn_(w) ? SWIM_EN_[w] : null); });
    if (words.indexOf(null) >= 0) return null;
    en = words.join(' ');
  }
  var lead = el.length - el.replace(/^\s+/, '').length, trail = el.length - el.replace(/\s+$/, '').length;
  return el.substring(0, lead) + en + el.substring(el.length - trail);
}

// ---------------------------------------------------------------------------------------------
// Αθλητές (από το φύλλο "Στοιχεία Αθλητών/τριων")
// ---------------------------------------------------------------------------------------------

var SWIM_ATHLETE_COLUMNS = {
  id: ['UNIQUE_ID', 'ΑΡΙΘΜΟΣ ΜΗΤΡΩΟΥ', 'ΜΗΤΡΩΟ', 'Α.Μ.', 'ΑΜ'],
  name: ['ΟΝΟΜΑΤΕΠΩΝΥΜΟ', 'ΟΝΟΜΑ'],
  gender: ['ΦΥΛΟ'],
  birthYear: ['ΕΤΟΣ ΓΕΝΝΗΣΗΣ', 'ΕΤΟΣ'],
  category: ['ΚΑΤΗΓΟΡΙΑ'],
  club: ['ΣΩΜΑΤΕΙΟ', 'ΟΜΙΛΟΣ']
};

function swimNormText_(s) {
  return String(s === null || s === undefined ? '' : s).normalize('NFD').replace(/[̀-ͯ]/g, '')
    .toUpperCase().replace(/\s+/g, ' ').trim();
}

function swimHeaderMap_(headerRow) {
  var norm = headerRow.map(swimNormText_);
  var map = {};
  Object.keys(SWIM_ATHLETE_COLUMNS).forEach(function (key) {
    var names = SWIM_ATHLETE_COLUMNS[key];
    for (var i = 0; i < names.length && map[key] === undefined; i++) {
      var idx = norm.indexOf(names[i]);
      if (idx >= 0) map[key] = idx;
    }
  });
  return map;
}

/**
 * Επιστρέφει { sheet, athletes: [{id, name, gender, birthYear, category, club, aliases}] } χωρίς διπλότυπα μητρώα, και μετά τους
 * διεθνείς αθλητές ({…, nation, waId, intl: true}).
 */
function swimAthletes_() {
  var list = swimRegistryAthletes_();
  var ss = swimDataSpreadsheet_();
  var aliases = swimAliasRows_(ss.getSheetByName(SWIM_ALIAS_SHEET));
  list.athletes.forEach(function (a) { a.aliases = aliases[a.id] || []; });
  var seen = {};
  list.athletes.forEach(function (a) { seen[a.id] = true; });
  swimIntlRows_(ss.getSheetByName(SWIM_INTL_SHEET)).forEach(function (r) {
    if (seen[r.id]) return;
    seen[r.id] = true;
    list.athletes.push({ id: r.id, name: r.name, gender: r.gender, birthYear: r.birthYear, category: '', club: r.club, nation: r.nation,
      waId: r.waId, aliases: r.aliases, intl: true });
  });
  return list;
}

/** Το μητρώο της ΚΟΕ: { sheet, athletes: [{id, name, gender, birthYear, category, club}] } χωρίς διπλότυπα μητρώα. */
function swimRegistryAthletes_() {
  var ss = swimDataSpreadsheet_();
  var preferred = swimProps_().getProperty('SWIM_ATHLETES_SHEET') || SWIM_ATHLETES_SHEET;
  var sheet = ss.getSheetByName(preferred);
  var candidates = sheet ? [sheet] : ss.getSheets();

  for (var s = 0; s < candidates.length; s++) {
    var sh = candidates[s];
    var lastCol = sh.getLastColumn(), lastRow = sh.getLastRow();
    if (lastCol < 2 || lastRow < 2) continue;
    var map = swimHeaderMap_(sh.getRange(1, 1, 1, lastCol).getValues()[0]);
    if (map.id === undefined || map.name === undefined) continue;

    var rows = sh.getRange(2, 1, lastRow - 1, lastCol).getValues();
    var seen = {}, athletes = [];
    var cell = function (row, key) {
      return map[key] === undefined ? '' : String(row[map[key]] === null ? '' : row[map[key]]).trim();
    };
    rows.forEach(function (row) {
      var id = cell(row, 'id');
      var name = cell(row, 'name');
      if (!id || !name || seen[id]) return;
      seen[id] = true;
      athletes.push({ id: id, name: name, gender: cell(row, 'gender'), birthYear: cell(row, 'birthYear'), category: cell(row, 'category'), club: cell(row, 'club') });
    });
    athletes.sort(function (a, b) { return a.name.localeCompare(b.name, 'el'); });
    return { sheet: sh.getName(), athletes: athletes };
  }

  return { sheet: '', athletes: [] };
}

/** Το όνομα για σύγκριση: κεφαλαία χωρίς τόνους, μόνο γράμματα, οι λέξεις με αλφαβητική σειρά (επώνυμο και όνομα με όποια σειρά). */
function swimNameKey_(name) {
  return swimNormText_(name).replace(/[^A-ZΑ-Ω ]/g, ' ').split(' ').filter(function (w) { return w; }).sort().join(' ');
}

/** Οι διεθνείς αθλητές του φύλλου τους: [{id, name, nation, gender, birthYear, club, waId, aliases}]. */
function swimIntlRows_(sh) {
  if (!sh || sh.getLastRow() < 2) return [];
  var values = sh.getRange(2, 1, sh.getLastRow() - 1, SWIM_INTL_HEADERS.length).getValues();
  var text = function (v) { return String(v === null || v === undefined ? '' : v).trim(); };
  return values.filter(function (row) { return text(row[0]) && text(row[1]); }).map(function (row) {
    return { id: text(row[0]), name: text(row[1]), nation: text(row[2]).toUpperCase(), gender: text(row[3]), birthYear: text(row[4]),
      club: text(row[5]), waId: text(row[6]), aliases: text(row[7]).split(';').map(function (x) { return x.trim(); }).filter(function (x) { return x; }) };
  });
}

/** Οι άλλες γραφές των ονομάτων των αθλητών του μητρώου, ανά αριθμό μητρώου. */
function swimAliasRows_(sh) {
  var map = {};
  if (!sh || sh.getLastRow() < 2) return map;
  sh.getRange(2, 1, sh.getLastRow() - 1, 2).getValues().forEach(function (row) {
    var id = String(row[0] === null ? '' : row[0]).trim(), alias = String(row[1] === null ? '' : row[1]).trim();
    if (!id || !alias) return;
    (map[id] = map[id] || []).push(alias);
  });
  return map;
}

/** Ένα φύλλο του κύριου αρχείου με τις επικεφαλίδες του (δημιουργείται την πρώτη φορά). */
function swimSheetWithHeaders_(name, headers) {
  var ss = swimDataSpreadsheet_();
  var sh = ss.getSheetByName(name);
  if (sh) return sh;
  sh = ss.insertSheet(name);
  sh.getRange(1, 1, 1, headers.length).setValues([headers]).setFontWeight('bold');
  sh.setFrozenRows(1);
  return sh;
}

/**
 * Ένας διεθνής αθλητής (από τα επίσημα αποτελέσματα στο Kinovea, 2.7.6) στο φύλλο «Διεθνείς αθλητές», με μοναδικό κωδικό: WA και ο
 * κωδικός του στη World Aquatics, αλλιώς X-<ΧΩΡΑ>-<αύξων>. Αν υπάρχει ήδη (ίδιος κωδικός World Aquatics, ή ίδιο όνομα, χώρα και έτος
 * γέννησης) επιστρέφει τον κωδικό του. Ίδιο όνομα και χώρα χωρίς έτος γέννησης στον έναν από τους δύο: duplicates, για να διαλέξει ο
 * αναλυτής (force: νέος αθλητής).
 */
function swimAddAthlete_(req) {
  var a = req.athlete || {};
  var name = String(a.name || '').replace(/\s+/g, ' ').trim();
  var nation = String(a.nation || '').trim().toUpperCase();
  if (!name || !/^[A-Z]{3}$/.test(nation))
    return { ok: false, error: swimT_('Χρειάζονται το ονοματεπώνυμο και η χώρα (κωδικός τριών γραμμάτων, π.χ. ITA).') };
  if (nation === 'GRE')
    return { ok: false, error: swimT_('Οι αθλητές της Ελλάδας είναι στο μητρώο της ΚΟΕ, με τον αριθμό μητρώου τους.') };

  var wa = String(a.waId || '').replace(/\D/g, '');
  var born = String(a.birthYear || '').replace(/\D/g, '');
  if (born.length !== 4) born = '';
  var aliases = (a.aliases || []).map(function (x) { return String(x).replace(/\s+/g, ' ').trim(); })
    .filter(function (x) { return x && x !== name; });
  var sh = swimSheetWithHeaders_(SWIM_INTL_SHEET, SWIM_INTL_HEADERS);
  var rows = swimIntlRows_(sh);
  var key = swimNameKey_(name);
  var i;
  if (wa) {
    for (i = 0; i < rows.length; i++)
      if (rows[i].waId === wa || rows[i].id === 'WA' + wa) return { ok: true, id: rows[i].id, existed: true };
  }

  var maybe = [];
  for (i = 0; i < rows.length; i++) {
    var r = rows[i];
    if (r.nation !== nation || (wa && r.waId && r.waId !== wa)) continue;
    var same = swimNameKey_(r.name) === key || r.aliases.some(function (x) { return swimNameKey_(x) === key; });
    if (!same) continue;
    if (born && r.birthYear === born) return { ok: true, id: r.id, existed: true };
    if (!born || !r.birthYear) maybe.push({ id: r.id, name: r.name, nation: r.nation, birthYear: r.birthYear });
  }

  if (maybe.length && !req.force)
    return { ok: false, duplicates: maybe, error: swimT_('Μοιάζει με αθλητή που υπάρχει ήδη στους διεθνείς.') };

  var id = wa ? 'WA' + wa : swimNextIntlId_(rows, nation);
  sh.appendRow([id, name, nation, String(a.gender || '').trim(), born, String(a.club || '').trim(), wa, aliases.join('; '), new Date()]);
  return { ok: true, id: id, created: true };
}

/**
 * Ο επόμενος κωδικός διεθνούς αθλητή χωρίς κωδικό World Aquatics: X-ITA-0001, X-ITA-0002… Ο τελευταίος που δόθηκε κρατιέται στις
 * ιδιότητες του script: ένας κωδικός δεν ξαναδίνεται ακόμη κι αν σβηστεί η γραμμή του (αγώνες μπορεί να τον έχουν ήδη).
 */
function swimNextIntlId_(rows, nation) {
  var max = 0, re = new RegExp('^X-' + nation + '-(\\d+)$');
  rows.forEach(function (r) { var m = re.exec(r.id); if (m) max = Math.max(max, Number(m[1])); });
  var props = PropertiesService.getScriptProperties();
  var key = 'SWIM_INTL_LAST_' + nation;
  var last = Number(props.getProperty(key) || 0);
  var next = Math.max(max, isNaN(last) ? 0 : last) + 1;
  props.setProperty(key, String(next));
  return 'X-' + nation + '-' + ('000' + next).slice(-4);
}

/**
 * Μια άλλη γραφή του ονόματος ενός αθλητή (π.χ. με λατινικά σε αποτελέσματα του εξωτερικού, 2.7.6): των διεθνών στη γραμμή τους, του
 * μητρώου στο φύλλο «Άλλες γραφές ονομάτων». Μία φορά η καθεμία.
 */
function swimAddAlias_(req) {
  var id = String(req.id === undefined || req.id === null ? '' : req.id).trim();
  var alias = String(req.alias || '').replace(/\s+/g, ' ').trim();
  if (!id || !alias) return { ok: false, error: swimT_('Χρειάζονται ο κωδικός του αθλητή και το όνομα.') };
  var key = swimNameKey_(alias);

  var ss = swimDataSpreadsheet_();
  var intl = ss.getSheetByName(SWIM_INTL_SHEET);
  var rows = swimIntlRows_(intl);
  for (var i = 0; i < rows.length; i++) {
    if (rows[i].id !== id) continue;
    if (swimNameKey_(rows[i].name) === key || rows[i].aliases.some(function (x) { return swimNameKey_(x) === key; }))
      return { ok: true, existed: true };
    var list = rows[i].aliases.concat([alias]);
    var values = intl.getRange(2, 1, intl.getLastRow() - 1, 1).getValues();
    for (var r = 0; r < values.length; r++) {
      if (String(values[r][0]).trim() === id) {
        intl.getRange(r + 2, 8).setValue(list.join('; '));
        return { ok: true, created: true };
      }
    }
  }

  var known = swimAliasRows_(ss.getSheetByName(SWIM_ALIAS_SHEET))[id] || [];
  if (known.some(function (x) { return swimNameKey_(x) === key; })) return { ok: true, existed: true };
  swimSheetWithHeaders_(SWIM_ALIAS_SHEET, SWIM_ALIAS_HEADERS).appendRow([id, alias, new Date()]);
  return { ok: true, created: true };
}

// ---------------------------------------------------------------------------------------------
// Upsert: race JSON -> sheet
// ---------------------------------------------------------------------------------------------

function swimUpsertRace_(rawRace, opts) {
  if (!rawRace) throw new Error(swimT_('Λείπουν τα δεδομένα του αγώνα.'));
  // 2.11.0: τα μέρη του PDF (σύντομη / πλήρης ανάλυση) και αν ζητιέται PDF (οι σελίδες του φτιάχνονται μόνο τότε· από το μενού πάντα).
  var parts = opts && opts.parts ? opts.parts : swimPdfParts_(null);
  var forPdf = !opts || opts.pdf !== false;
  var race = swimNormalizeRace_(rawRace);
  if (!race.id) throw new Error(swimT_('Λείπει το id του αγώνα.'));
  if (race.kind !== 'training' && !race.checkpoints.length) throw new Error(swimT_('Δεν υπάρχουν σημεία ελέγχου (αποστάσεις).'));
  // Η γλώσσα του report κρατιέται με τον αγώνα στο ευρετήριο (για τα report και τα PDF από το μενού)· τα ελληνικά χωρίς κλειδί.
  if (SWIM_LANG_ === 'en') race.lang = 'en';

  // (2.16.6) Πόσο κράτησε κάθε βήμα (ms), για το μήνυμα του PDF στο Kinovea.
  var steps = {}, lap = Date.now();
  var step = function (name) { var now = Date.now(); steps[name] = (steps[name] || 0) + now - lap; lap = now; };
  var analysis = swimAnalyze_(race);
  var extras = race.kind === 'training' ? {} : swimComparisons_(race);
  // 2.17.0: της τεχνικής ανάλυσης: η προηγούμενη ανάλυση του αθλητή και το elite που διάλεξε ο αναλυτής.
  if (race.kind === 'training') {
    try { extras.techCompare = swimTechCompare_(race); } catch (e) { extras.techCompare = null; }
  }
  var ss = swimReportsSpreadsheet_();
  step('compare');
  // 2.13.0: οι αξιολογήσεις τεχνικής στο φύλλο «Αξιολογήσεις τεχνικής» (μία γραμμή η καθεμία) και η πρόοδος του αθλητή για το report.
  if (swimTechEvalList_(race).length) {
    try {
      swimSaveEvals_(ss, race);
      extras.evalHistory = swimEvalHistory_(ss, race);
    } catch (e) {
      extras.evalHistory = null;
    }
    step('evals');
  }
  // Ύψος της σελίδας του PDF (μετριέται μία φορά από το ίδιο το Google): οι αλλαγές σελίδας του layout.
  extras.pageHeight = function (width) { return swimPdfPageHeight_(ss, width); };
  var layout = swimBuildLayout_(race, analysis, extras);
  step('layout');

  var index = swimIndexSheet_(ss);
  var entry = swimFindIndexEntry_(index, race.id);

  var desiredName = swimSheetBaseName_(race);
  var sheet = entry && entry.sheetId ? swimSheetById_(ss, entry.sheetId) : null;
  var rebuilt = false;

  if (!sheet) {
    sheet = ss.insertSheet(swimUniqueSheetName_(ss, desiredName, null));
    rebuilt = true;
  } else if (swimNameRoot_(sheet.getName()) !== desiredName && entry.prevBaseName !== null &&
             swimNameRoot_(sheet.getName()) === entry.prevBaseName) {
    // Το όνομα το είχαμε δώσει εμείς και άλλαξαν τα στοιχεία (π.χ. επιλέχθηκε αθλητής): μετονομασία.
    // Αν ο χρήστης μετονόμασε το φύλλο με το χέρι, το αφήνουμε όπως είναι.
    var newName = swimUniqueSheetName_(ss, desiredName, sheet);
    if (newName !== sheet.getName()) sheet.setName(newName);
  }

  var stored = swimSplitSignature_(entry ? entry.layoutSig : '');
  step('index');
  if (rebuilt || !entry || stored.grid !== layout.signature) {
    var placed = swimRenderLayout_(sheet, layout);
    rebuilt = true;
    step('render');
    if (placed) {
      steps.imagesNew = placed.inserted;
      steps.imagesKept = placed.kept;
    }
  }

  swimWriteInputs_(sheet, race, analysis, layout);
  SpreadsheetApp.flush();
  step('inputs');

  // Τα γραφήματα μετά τις τιμές: οι εικόνες του Kinovea όπου είναι για τις τρέχουσες τιμές, αλλιώς γραφήματα του Google.
  var charts = swimPlaceChartItems_(sheet, layout, race, rebuilt, rebuilt ? '' : stored.charts);
  step('charts');

  var kpi = swimReadKpis_(sheet, layout, analysis);
  // Οι σελίδες του PDF: η πρώτη σελίδα «Με μια ματιά» (2.8.0), η σύντομη ανάλυση και τα σχόλια στο τέλος της πλήρους (2.11.0), μόνο για
  // τους αγώνες, με τη σελίδα της αναφοράς.
  // 2.12.0: σε δύο αρχεία, η πλήρης ανάλυση (με την πρώτη σελίδα και τα σχόλια) και χωριστά η σύντομη.
  var quick = forPdf ? swimPdfPages_(race, analysis, extras, kpi, layout, parts.separate ? { short: false, full: true } : parts) : null;
  var quickShort = forPdf && parts.separate ? swimPdfPages_(race, analysis, extras, kpi, layout, { short: true, full: false }) : null;
  if (quickShort && !quickShort.v2) quickShort = null;
  // Τα γραφήματα της σύντομης ανάλυσης: όσα δεν έχουν εικόνα του Kinovea για τις τρέχουσες τιμές τους ζητιούνται όπως της αναφοράς.
  var v2block = quickShort ? quickShort.v2 : (quick && quick.v2 ? quick.v2 : null);
  var v2charts = v2block ? v2block.charts : [];
  var v2missing = v2charts.filter(function (c) { return !c.fileId && swimChartHasValues_(c.data); });
  var v2stale = v2missing.filter(function (c) { return !!(race.chartImages || {})[c.key]; }).map(function (c) { return c.key; });
  var sheetUrl = ss.getUrl() + '#gid=' + sheet.getSheetId();
  swimSaveIndexEntry_(index, entry, race, sheet, layout.signature + '\n' + charts.placement, kpi.finalTime);
  if (race.kind !== 'training') swimWriteSummary_(race, analysis, kpi, sheetUrl);
  // (2.28.0) Ομαδικό: και μία γραμμή για κάθε κολυμβητή του KOE App, με το σκέλος του.
  if (swimIsRelayOfFour_(race)) swimWriteRelaySummaries_(race, analysis, sheetUrl);
  // (2.30.0) Ο μέσος ΔΑΚ της ανάλυσης (ο ίδιος με το PDF) στις ζώνες του αγωνίσματός της· ένα λάθος εδώ δεν σταματά την ανάλυση.
  if (SWIM_DAK_ZONES) {
    try { swimDakNote_(ss, race, kpi.dak); } catch (e) { /* χωρίς ενημέρωση των ζωνών */ }
    step('dak');
  }

  var result = {
    ok: true,
    version: SWIM_VERSION,
    raceId: race.id,
    sheetId: sheet.getSheetId(),
    sheetName: sheet.getName(),
    sheetUrl: sheetUrl,
    rebuilt: rebuilt,
    print: layout.print,
    rows: analysis.rows.map(function (row) {
      return {
        d: row.d, t: row.t, segTime: row.segTime, vel: row.vel, avgVel: row.avgVel,
        strokes: row.strokes, sr: row.sr, dps: row.dps, srExact: row.srExact, style: row.style
      };
    }),
    blocks: analysis.blocks.map(function (b) { return { from: b.from, to: b.to, time: b.time, dak: b.dak, swolf: b.swolf }; }),
    start: analysis.start,
    turns: analysis.turns,
    finish: analysis.finish,
    summary: analysis.summary,
    compare: {
      pb: extras.pb ? extras.pb.label : '',
      elite: extras.elite ? extras.elite.label : '',
      finalists: (extras.finalists || []).length,
      benchmarks: !!extras.benchmarks
    },
    warnings: analysis.warnings,
    charts: charts.data.concat(v2charts.map(function (c) { return c.data; })),
    chartsMissing: charts.missing.concat(v2missing.map(function (c) { return c.key; }))
  };
  step('finish');
  // (2.16.6) Τα βήματα: ο χειριστής του αιτήματος τα βάζει στα timings της απάντησης (από το μενού αγνοούνται).
  result.steps = steps;
  Object.defineProperty(result, 'quick', { value: quick, enumerable: false });
  // 2.12.0: η σύντομη ανάλυση του δεύτερου αρχείου (null: ένα αρχείο, ή η σύντομη δεν χωρά στις τρεις σελίδες).
  Object.defineProperty(result, 'quickShort', { value: quickShort, enumerable: false });
  Object.defineProperty(result, 'separate', { value: !!parts.separate, enumerable: false });
  // 2.9.5: τα γραφήματα με εικόνα του Kinovea για άλλες τιμές (το PDF τα ζητά ξανά μία φορά, swimChartsAgain_).
  Object.defineProperty(result, 'chartsStale', { value: (charts.stale || []).concat(v2stale), enumerable: false });
  // 2.22.0: ο αγώνας, η ανάλυσή του και οι συγκρίσεις του (ΑΡ, αναφορά), για τις σελίδες της 2ης έκδοσης.
  Object.defineProperty(result, 'v2src', { value: { race: race, analysis: analysis, extras: extras }, enumerable: false });
  return result;
}

/** Η υπογραφή του ευρετηρίου: του φύλλου (layout) και, στη δεύτερη γραμμή, της θέσης των γραφημάτων. */
function swimSplitSignature_(s) {
  var text = String(s === null || s === undefined ? '' : s), i = text.indexOf('\n');
  return i < 0 ? { grid: text, charts: '' } : { grid: text.substring(0, i), charts: text.substring(i + 1) };
}

/** Οι τιμές των KPI από το φύλλο (μετά τους τύπους, ώστε να μετρούν και όσα γράφτηκαν με το χέρι). */
function swimReadKpis_(sheet, layout, analysis) {
  var read = function (cell) {
    if (!cell) return '';
    try { return sheet.getRange(cell.r, cell.c).getValue(); } catch (e) { return ''; }
  };
  var num = function (v, fallback) { return typeof v === 'number' && isFinite(v) ? v : (fallback === undefined || fallback === null ? '' : fallback); };
  var k = layout.kpi || {};
  var s = analysis.summary || {};
  var out = {
    finalTime: num(read(k.finalTime), s.finalTime),
    avgVel: num(read(k.avgVel), s.avgVel),
    totalStrokes: num(read(k.totalStrokes), s.totalStrokes),
    sr: num(read(k.sr), s.avgSr),
    dps: num(read(k.dps), s.avgDps),
    dak: num(read(k.dak), s.avgDak)
  };
  // 2.9.5: και ο ΔΑΚ κάθε 50άρι (για την πρώτη σελίδα του PDF).
  if (SWIM_DAK50) out.dak50 = swimReadDak50_(sheet, layout, analysis);
  return out;
}

/**
 * (2.9.5) Ο ΔΑΚ κάθε 50άρι: [{ k (το πολλοστό 50άρι), v }], από τη στήλη H του πίνακα «Ανά 50» με μία ανάγνωση (μετρά και ό,τι
 * γράφτηκε με το χέρι), αλλιώς της ανάλυσης. Οι γραμμές του πίνακα είναι τα 50άρια της ανάλυσης, με την ίδια σειρά.
 */
function swimReadDak50_(sheet, layout, analysis) {
  var blocks = (analysis && analysis.blocks) || [];
  var p = layout && layout.per50, vals = [];
  if (p && p.first > 0 && p.last - p.first + 1 === blocks.length) {
    try { vals = sheet.getRange(p.first, 8, blocks.length, 1).getValues(); } catch (e) { vals = []; }
  }
  return blocks.map(function (b, i) {
    var v = vals[i] ? vals[i][0] : null;
    return { k: Math.round(b.to / 50), v: typeof v === 'number' && isFinite(v) && v > 0 ? v : swimQuickNum_(b.dak) };
  });
}

// ---------------------------------------------------------------------------------------------
// Πίνακας "Αναλύσεις Αγώνων" στο κύριο αρχείο (μία γραμμή ανά ανάλυση, με το unique_id)
// ---------------------------------------------------------------------------------------------

var SWIM_SUMMARY_HEADERS = ['unique_id', 'ΟΝΟΜΑΤΕΠΩΝΥΜΟ', 'ΣΩΜΑΤΕΙΟ', 'ΚΑΤΗΓΟΡΙΑ', 'Ημερομηνία', 'Διοργάνωση', 'Τόπος', 'Φάση',
  'Αγώνισμα', 'Απόσταση', 'Πισίνα', 'Τελικός χρόνος', 'Μέση ταχύτητα', 'Συνολικές χεριές', 'Μέση συχνότητα', 'Μέσο DPS',
  'Μέσος ΔΑΚ', 'Χρόνος 15μ.', 'Χρόνοι ανά 50μ.', 'Report', 'PDF', 'Race ID', 'Ενημέρωση'];
var SWIM_SUM = { pdf: 20, raceId: 21 };

function swimSummarySheet_(ss) {
  var sh = ss.getSheetByName(SWIM_SUMMARY_SHEET);
  if (!sh) {
    sh = ss.insertSheet(SWIM_SUMMARY_SHEET);
    sh.getRange(1, 1, 1, SWIM_SUMMARY_HEADERS.length).setValues([SWIM_SUMMARY_HEADERS])
      .setFontWeight('bold').setBackground(SWIM_COLORS.header);
    sh.setFrozenRows(1);
  }
  return sh;
}

function swimSummaryRow_(sh, raceId) {
  var last = sh.getLastRow();
  if (last < 2) return null;
  var ids = sh.getRange(2, SWIM_SUM.raceId + 1, last - 1, 1).getValues();
  for (var i = 0; i < ids.length; i++) if (String(ids[i][0]) === raceId) return i + 2;
  return null;
}

function swimSplits50_(analysis) {
  var at = {};
  analysis.rows.forEach(function (r) { if (r.t !== null) at[r.d] = r.t; });
  var out = [], prev = 0;
  for (var d = 50; at[d] !== undefined; d += 50) {
    out.push((at[d] - prev).toFixed(2));
    prev = at[d];
  }
  return out.join(' / ');
}

function swimWriteSummary_(race, analysis, kpi, sheetUrl) {
  var sh = swimSummarySheet_(swimDataSpreadsheet_());
  var row = swimSummaryRow_(sh, race.id);
  var pdf = row ? sh.getRange(row, SWIM_SUM.pdf + 1).getValue() : '';
  var values = swimSummaryValues_(race, analysis, kpi, sheetUrl, pdf);
  var r = row || sh.getLastRow() + 1;
  sh.getRange(r, 1, 1, values.length).setValues([values]);
}

/** Η γραμμή ενός αγώνα στο "Αναλύσεις Αγώνων" (με τις στήλες του SWIM_SUMMARY_HEADERS). */
function swimSummaryValues_(race, analysis, kpi, sheetUrl, pdf) {
  var num = function (v) { return typeof v === 'number' && isFinite(v) ? Math.round(v * 100) / 100 : ''; };
  var t15 = null;
  analysis.rows.forEach(function (r) { if (r.d === 15) t15 = r.t; });
  var idValue = /^\d+$/.test(race.athleteId) ? Number(race.athleteId) : race.athleteId;
  return [idValue, race.athlete, race.club, race.category, race.date, race.competition, race.location, race.round,
    swimIndexEventLabel_(race) + (race.dq ? ' (DQ)' : ''), race.distanceLabel, swimPoolLabel_(race),
    num(kpi.finalTime), num(kpi.avgVel), num(kpi.totalStrokes), num(kpi.sr), num(kpi.dps), num(kpi.dak),
    t15 === null ? '' : Math.round(t15 * 100) / 100, swimSplits50_(analysis), sheetUrl || '', pdf || '', race.id,
    Utilities.formatDate(new Date(), Session.getScriptTimeZone(), 'dd/MM/yyyy HH:mm')];
}

/** KPI από την ανάλυση (χωρίς φύλλο report), για αγώνες που καταχωρίζονται χωρίς report (βιβλιοθήκη). */
function swimKpisFromAnalysis_(analysis) {
  var s = analysis.summary || {};
  return { finalTime: s.finalTime, avgVel: s.avgVel, totalStrokes: s.totalStrokes, sr: s.avgSr, dps: s.avgDps, dak: s.avgDak };
}

function swimSetSummaryPdf_(raceId, url) {
  var sh = swimSummarySheet_(swimDataSpreadsheet_());
  var row = swimSummaryRow_(sh, raceId);
  if (row) sh.getRange(row, SWIM_SUM.pdf + 1).setValue(url);
  // (2.28.0) Και οι γραμμές των κολυμβητών ενός ομαδικού («<αγώνας>#<σκέλος>»): το PDF της ομάδας.
  var last = sh.getLastRow();
  if (last < 2 || !raceId) return;
  var ids = sh.getRange(2, SWIM_SUM.raceId + 1, last - 1, 1).getValues();
  for (var i = 0; i < ids.length; i++) {
    if (String(ids[i][0]).indexOf(raceId + '#') === 0) sh.getRange(i + 2, SWIM_SUM.pdf + 1).setValue(url);
  }
}

// ---------------------------------------------------------------------------------------------
// (2.28.0) Ομαδικό: κάθε κολυμβητής του KOE App με το σκέλος του στην καρτέλα του
// ---------------------------------------------------------------------------------------------

/** Ο κολυμβητής ενός σκέλους (1–4) του ομαδικού, null όταν δεν είναι γνωστός. */
function swimRelayLegOf_(race, leg) {
  var list = race && race.relayLegs ? race.relayLegs : [];
  for (var i = 0; i < list.length; i++) if (list[i].leg === leg) return list[i];
  return null;
}

/** Ομαδικό τεσσάρων σκελών (4x50, 4x100, 4x200), όχι προσπάθειες προπόνησης. */
function swimIsRelayOfFour_(race) {
  return !!(race && race.relay && race.kind !== 'training' && race.distance >= 4 && race.distance % 4 === 0);
}

/**
 * (2.28.0) Οι τιμές του σκέλους ενός κολυμβητή από την ανάλυση της ομάδας: ο χρόνος του (από την επαφή του προηγούμενου· του 1ου από το
 * σήμα), η μέση ταχύτητα, οι χεριές του (όταν όλα τα τμήματά του έχουν), η συχνότητα και το μήκος της καθαρής κολύμβησής του (όπως η
 * σύνοψη του αγώνα), ο ΔΑΚ των 50άρι του, τα 15 (από το σήμα, ή από την επαφή στις αλλαγές) και τα 50άριά του.
 */
function swimRelayLegKpis_(race, analysis, leg) {
  var L = race.distance / 4, from = (leg - 1) * L, to = leg * L, k = race.k || 1;
  var at = { 0: 0 };
  (analysis.rows || []).forEach(function (r) { if (r.t !== null && r.t !== undefined) at[r.d] = r.t; });
  var has = function (d) { return at[d] !== undefined && at[d] !== null && isFinite(at[d]); };
  var t0 = has(from) ? at[from] : null, t1 = has(to) ? at[to] : null;
  var time = t0 !== null && t1 !== null && t1 > t0 ? t1 - t0 : null;
  var rows = (analysis.rows || []).filter(function (r) { return r.d > from + 1e-9 && r.d <= to + 1e-9; });
  var strokes = null;
  if (rows.length && rows.every(function (r) { return typeof r.strokes === 'number' && isFinite(r.strokes); })) {
    strokes = rows.reduce(function (s, r) { return s + r.strokes; }, 0);
  }
  var cyc = 0, cycT = 0, cs = 0, cd = 0;
  rows.forEach(function (r) {
    if (r.sr === null || r.sr === undefined || !(r.segTime > 0)) return;
    var c = r.sr * r.segTime / 60;
    cyc += c; cycT += r.segTime; cs += c * (r.ppc || 1); cd += (r.d - r.prevD) * k;
  });
  var daks = (analysis.blocks || []).filter(function (b) {
    return b.from >= from - 1e-9 && b.to <= to + 1e-9 && b.dak !== null && b.dak !== undefined && isFinite(b.dak);
  }).map(function (b) { return b.dak; });
  var splits = [];
  for (var d = from + 50; d <= to + 1e-9; d += 50) {
    if (!has(d) || !has(d - 50)) { splits = []; break; }
    splits.push((at[d] - at[d - 50]).toFixed(2));
  }
  return { finalTime: time, avgVel: time ? L * k / time : null, totalStrokes: strokes, sr: cycT > 0 ? cyc * 60 / cycT : null,
    dps: cs > 0 ? cd / cs : null, dak: daks.length ? daks.reduce(function (a, b) { return a + b; }, 0) / daks.length : null,
    t15: has(from + 15) && t0 !== null ? at[from + 15] - t0 : null, splits: splits.join(' / ') };
}

/**
 * (2.28.0) Η γραμμή ενός κολυμβητή του ομαδικού στο «Αναλύσεις Αγώνων»: ο αθλητής του KOE App, το σκέλος του ως αγώνισμα («fs σκέλος»,
 * όπως τα σκέλη της βιβλιοθήκης: δεν μπαίνει στα PB των ατομικών), η απόστασή του, οι τιμές του σκέλους, Race ID «<αγώνας>#<σκέλος>».
 */
function swimRelayLegSummaryValues_(race, analysis, l, sheetUrl, pdf) {
  var num = function (v) { return typeof v === 'number' && isFinite(v) ? Math.round(v * 100) / 100 : ''; };
  var kpi = swimRelayLegKpis_(race, analysis, l.leg);
  var L = race.distance / 4;
  var style = ['fs', 'bk', 'br', 'fly'].indexOf(l.style) >= 0 ? l.style : swimStyleAt_(race, l.leg * L);
  var label = swimIndexEventLabel_({ style: style, relay: false, relayLeg: String(l.leg), kind: 'race' }) + (race.dq ? ' (DQ)' : '');
  var idValue = /^\d+$/.test(l.athleteId) ? Number(l.athleteId) : l.athleteId;
  return [idValue, l.athlete, l.club || race.club, l.category, race.date, race.competition, race.location, race.round,
    label, String(L), swimPoolLabel_(race), num(kpi.finalTime), num(kpi.avgVel), num(kpi.totalStrokes), num(kpi.sr), num(kpi.dps),
    num(kpi.dak), num(kpi.t15), kpi.splits, sheetUrl || '', pdf || '', race.id + '#' + l.leg,
    Utilities.formatDate(new Date(), Session.getScriptTimeZone(), 'dd/MM/yyyy HH:mm')];
}

/**
 * (2.28.0) Οι γραμμές των κολυμβητών ενός ομαδικού στο «Αναλύσεις Αγώνων»: μία για κάθε σκέλος με αθλητή του KOE App (η καρτέλα του
 * δείχνει το σκέλος του)· η γραμμή ενός σκέλους που έμεινε χωρίς αθλητή του KOE App φεύγει. Η γραμμή της ομάδας μένει όπως ήταν.
 */
function swimWriteRelaySummaries_(race, analysis, sheetUrl) {
  if (!swimIsRelayOfFour_(race)) return;
  var sh = swimSummarySheet_(swimDataSpreadsheet_());
  var teamRow = swimSummaryRow_(sh, race.id);
  var teamPdf = teamRow ? sh.getRange(teamRow, SWIM_SUM.pdf + 1).getValue() : '';
  for (var n = 1; n <= 4; n++) {
    var row = swimSummaryRow_(sh, race.id + '#' + n);
    var l = swimRelayLegOf_(race, n);
    if (!l || !l.athleteId) {
      if (row) sh.deleteRows(row, 1);
      continue;
    }
    var pdf = row ? sh.getRange(row, SWIM_SUM.pdf + 1).getValue() : '';
    var values = swimRelayLegSummaryValues_(race, analysis, l, sheetUrl, pdf || teamPdf);
    sh.getRange(row || sh.getLastRow() + 1, 1, 1, values.length).setValues([values]);
  }
}

/**
 * (2.28.0) Το PDF ενός αγώνα στο «Αρχεία Αθλητών/τριων» του KOE App: ενός ομαδικού με τους κολυμβητές του στην καρτέλα του καθενός
 * (μία γραμμή για κάθε κολυμβητή του KOE App, με την περιγραφή της αναφοράς αγώνα όπως πάντα), των άλλων όπως πριν. Η απάντηση όπως
 * του ενός αθλητή (ok, message, note), με το πλήθος των κολυμβητών (legs).
 */
function swimArchiveRaceReport_(raw, pdf, blob) {
  var race;
  try { race = swimNormalizeRace_(raw); } catch (e) { race = null; }
  if (!race || !swimIsRelayOfFour_(race) || !race.relayLegs) return swimArchiveReport_(raw, pdf, blob, swimRegistryRecordSafe_(raw));
  var results = [];
  race.relayLegs.forEach(function (l) {
    if (!l.athleteId) return;
    var record = null;
    try { record = swimRegistryRecord_(l.athleteId); } catch (e) { record = null; }
    var legRaw = Object.assign({}, raw, { id: race.id + '#' + l.leg, athleteId: l.athleteId, athlete: l.athlete });
    results.push(swimArchiveReport_(legRaw, pdf, blob, record));
  });
  var good = results.filter(function (r) { return r && r.ok; });
  if (!good.length) {
    return results.length ? results[0] : { ok: false, reason: 'registry',
      message: swimT_('Κανένας κολυμβητής της σκυταλοδρομίας δεν είναι από το KOE App: το PDF δεν μπήκε στο «Αρχεία Αθλητών/τριων».') };
  }
  var notes = good.filter(function (r) { return r.note; }).map(function (r) { return r.note; });
  var out = { ok: true, id: good[0].id, row: good[0].row, updated: good[0].updated, inFolder: good.every(function (r) { return r.inFolder; }),
    legs: good.length };
  out.note = swimTF_('στην καρτέλα {0} από τους {1} κολυμβητές', good.length, race.relayLegs.length) + (notes.length ? ' · ' + notes[0] : '');
  return out;
}

/** (2.28.0) Τα email των προπονητών ενός αγώνα: του αθλητή, ή των κολυμβητών ενός ομαδικού (χωρίς διπλά). */
function swimRaceCoaches_(raw, athleteRec) {
  var race;
  try { race = swimNormalizeRace_(raw); } catch (e) { race = null; }
  if (!race || !swimIsRelayOfFour_(race) || !race.relayLegs) return athleteRec ? athleteRec.coaches : [];
  var out = [], seen = {};
  race.relayLegs.forEach(function (l) {
    if (!l.athleteId) return;
    var rec = null;
    try { rec = swimRegistryRecord_(l.athleteId); } catch (e) { rec = null; }
    (rec && rec.coaches ? rec.coaches : []).forEach(function (c) {
      if (seen[String(c).toLowerCase()]) return;
      seen[String(c).toLowerCase()] = true;
      out.push(c);
    });
  });
  return out;
}

// ---------------------------------------------------------------------------------------------
// (2.10.0) Το PDF της αναφοράς στο «Αρχεία Αθλητών/τριων» του KOE App, με τον αριθμό μητρώου του αθλητή
// ---------------------------------------------------------------------------------------------

/** Το φύλλο των αρχείων των αθλητών στο κύριο αρχείο (KOE App): ένα αρχείο ανά γραμμή, με το profile_id του αθλητή. */
var SWIM_FILES_SHEET = 'Αρχεία Αθλητών/τριων';

/** Η περιγραφή του αρχείου: αναφορά αγώνα ή τεχνικής ανάλυσης (εκκινήσεις και στροφές). */
var SWIM_FILES_LABELS = { race: 'ΑΡΧΕΙΟ ΑΝΑΛΥΣΗΣ ΑΓΩΝΑ', training: 'ΑΡΧΕΙΟ ΤΕΧΝΙΚΗΣ ΑΝΑΛΥΣΗΣ' };

/** Πόσες από τις τελευταίες γραμμές του φύλλου κοιτάζει για να μάθει πώς είναι γραμμένες (ημερομηνία, διαδρομή αρχείου…). */
var SWIM_FILES_SAMPLE = 300;

/**
 * Το φύλλο του μητρώου (προτιμά το «Στοιχεία Αθλητών/τριων», αλλιώς όποιο φύλλο έχει στήλες unique_id και ΟΝΟΜΑΤΕΠΩΝΥΜΟ), όπως
 * το swimRegistryAthletes_: { sheet, map, header } ή null.
 */
function swimRegistrySheet_() {
  var ss = swimDataSpreadsheet_();
  var preferred = swimProps_().getProperty('SWIM_ATHLETES_SHEET') || SWIM_ATHLETES_SHEET;
  var sheet = ss.getSheetByName(preferred);
  var candidates = sheet ? [sheet] : ss.getSheets();
  for (var s = 0; s < candidates.length; s++) {
    var sh = candidates[s];
    var lastCol = sh.getLastColumn(), lastRow = sh.getLastRow();
    if (lastCol < 2 || lastRow < 2) continue;
    var header = sh.getRange(1, 1, 1, lastCol).getValues()[0];
    var map = swimHeaderMap_(header);
    if (map.id === undefined || map.name === undefined) continue;
    return { sheet: sh, map: map, header: header };
  }
  return null;
}

/**
 * Ο αθλητής του μητρώου της ΚΟΕ με αυτόν τον αριθμό μητρώου: { id (όπως είναι στο φύλλο), name, club, coaches: [email…] } (τα
 * email από τις στήλες «EMAIL ΠΡΟΠΟΝΗΤΗ…»), αλλιώς null (π.χ. διεθνής αθλητής ή χωρίς αθλητή).
 */
function swimRegistryRecord_(athleteId) {
  var id = String(athleteId === null || athleteId === undefined ? '' : athleteId).trim();
  if (!id) return null;
  var reg = swimRegistrySheet_();
  if (!reg) return null;
  var sh = reg.sheet, map = reg.map;
  var norm = reg.header.map(swimNormText_);
  var coachCols = [];
  norm.forEach(function (h, i) { if (h.indexOf('EMAIL') >= 0 && h.indexOf('ΠΡΟΠΟΝΗΤ') >= 0) coachCols.push(i); });
  var rows = sh.getRange(2, 1, sh.getLastRow() - 1, reg.header.length).getValues();
  var text = function (v) { return String(v === null || v === undefined ? '' : v).trim(); };
  for (var i = 0; i < rows.length; i++) {
    if (text(rows[i][map.id]) !== id) continue;
    var coaches = [], seen = {};
    coachCols.forEach(function (c) {
      text(rows[i][c]).split(/[;,\s]+/).forEach(function (e) {
        if (!/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(e) || seen[e.toLowerCase()]) return;
        seen[e.toLowerCase()] = true;
        coaches.push(e);
      });
    });
    return { id: rows[i][map.id], name: text(rows[i][map.name]), club: map.club === undefined ? '' : text(rows[i][map.club]), coaches: coaches };
  }
  return null;
}

/** Ο αθλητής του μητρώου ενός αγώνα (όπως έρχεται από το Kinovea), χωρίς ποτέ να αποτυγχάνει το αίτημα. */
function swimRegistryRecordSafe_(raw) {
  try {
    return swimRegistryRecord_(swimNormalizeRace_(raw).athleteId);
  } catch (e) {
    return null;
  }
}

/** Το φύλλο «Αρχεία Αθλητών/τριων» (με το όνομα του Script Property SWIM_FILES_SHEET, ή χωρίς κενά, τόνους και «/»), αλλιώς null. */
function swimFilesSheet_() {
  var ss = swimDataSpreadsheet_();
  var name = swimProps_().getProperty('SWIM_FILES_SHEET') || SWIM_FILES_SHEET;
  var sh = ss.getSheetByName(name);
  if (sh) return sh;
  var key = function (n) { return swimNormText_(n).replace(/[^A-ZΑ-Ω0-9]/g, ''); };
  var want = key(name);
  var all = ss.getSheets();
  for (var i = 0; i < all.length; i++) if (key(all[i].getName()) === want) return all[i];
  return null;
}

/**
 * Οι στήλες του «Αρχεία Αθλητών/τριων» (θέσεις από 0, -1 όταν δεν υπάρχει): από τις επικεφαλίδες, και η στήλη του αρχείου από
 * τις τιμές της (διαδρομές «…_Files_/…» της εφαρμογής), αλλιώς από την επικεφαλίδα «Αρχείο».
 */
function swimFilesColumns_(header, rows) {
  var norm = header.map(swimNormText_);
  var find = function (test) {
    for (var i = 0; i < norm.length; i++) if (test(norm[i])) return i;
    return -1;
  };
  var cols = {
    uid: find(function (h) { return h === 'UNIQUE_ID' || h === 'UNIQUEID' || h === 'UNIQUE ID'; }),
    profile: find(function (h) { return h === 'PROFILE_ID' || h === 'PROFILEID' || h === 'PROFILE ID'; }),
    date: find(function (h) { return h.indexOf('ΗΜΕΡΟΜΗΝΙΑ') >= 0; }),
    desc: find(function (h) { return h.indexOf('ΠΕΡΙΓΡΑΦΗ') >= 0; }),
    name: find(function (h) { return h === 'ΟΝΟΜΑΤΕΠΩΝΥΜΟ'; }),
    file: -1
  };
  var counts = {};
  rows.forEach(function (r) {
    r.forEach(function (v, i) { if (typeof v === 'string' && /_Files_\//.test(v)) counts[i] = (counts[i] || 0) + 1; });
  });
  Object.keys(counts).forEach(function (k) { if (cols.file < 0 || counts[k] > counts[cols.file]) cols.file = Number(k); });
  if (cols.file < 0) {
    cols.file = find(function (h) {
      return (h.indexOf('ΑΡΧΕΙΟ') === 0 || h === 'FILE' || h === 'PDF') && h.indexOf('ΠΕΡΙΓΡΑΦΗ') < 0 && h.indexOf('ΗΜΕΡΟΜΗΝΙΑ') < 0;
    });
  }
  return cols;
}

/** Οι μη κενές τιμές μιας στήλης (από τις γραμμές rows), από την τελευταία προς τα πάνω. */
function swimColumnSamples_(rows, col) {
  var out = [];
  if (col < 0) return out;
  for (var i = rows.length - 1; i >= 0; i--) {
    var v = rows[i][col];
    if (v !== '' && v !== null && v !== undefined) out.push(v);
  }
  return out;
}

/**
 * Η ημερομηνία εισαγωγής γραμμένη όπως οι άλλες γραμμές: ημερομηνία του φύλλου (Date), εκτός αν είναι κείμενο σαν το
 * String(new Date()) του Apps Script («Wed Oct 28 2026 08:12:00 GMT+0200 …») ή σαν «28/10/2026 08:12:00» (μέρα πρώτη).
 */
function swimFilesDate_(samples, now) {
  var tz = Session.getScriptTimeZone();
  var strings = samples.filter(function (v) { return typeof v === 'string'; });
  if (!strings.length || strings.length < samples.length / 2) return now;
  if (strings.some(function (v) { return /GMT[+-]\d{4}/.test(v); })) return String(now);
  var dayFirst = strings.some(function (v) { var m = v.match(/^(\d{1,2})\/(\d{1,2})\/\d{4}/); return m && Number(m[1]) > 12; });
  var monthFirst = strings.some(function (v) { var m = v.match(/^(\d{1,2})\/(\d{1,2})\/\d{4}/); return m && Number(m[2]) > 12; });
  if (dayFirst && !monthFirst) {
    var withTime = strings.filter(function (v) { return /^\d{1,2}\/\d{1,2}\/\d{4} \d{1,2}:\d{2}/.test(v); });
    if (!withTime.length) return Utilities.formatDate(now, tz, 'dd/MM/yyyy');
    return Utilities.formatDate(now, tz, /:\d{2}:\d{2}/.test(withTime[0]) ? 'dd/MM/yyyy HH:mm:ss' : 'dd/MM/yyyy HH:mm');
  }
  return now;
}

/** Ένας κωδικός 8 χαρακτήρων σε δεκαεξαδικό, σαν το UNIQUEID() της εφαρμογής, ο n-οστός για αυτόν τον αγώνα (n = 0, 1…). */
function swimFilesUid_(raceId, n) {
  var id = String(raceId || '').toLowerCase();
  if (!/^[0-9a-f]{32}$/.test(id)) {
    var bytes = Utilities.computeDigest(Utilities.DigestAlgorithm.MD5, String(raceId || ''));
    id = bytes.map(function (b) { var x = (b < 0 ? b + 256 : b).toString(16); return x.length < 2 ? '0' + x : x; }).join('');
  }
  return id.substring((n % 4) * 8, (n % 4) * 8 + 8);
}

/**
 * Ο φάκελος των αρχείων της εφαρμογής για τη στήλη του αρχείου («<πίνακας>_Files_»): ο φάκελος ενός αρχείου που ανέβηκε ήδη από την
 * εφαρμογή (με το όνομά του, από τις διαδρομές της στήλης), αλλιώς ο φάκελος με αυτό το όνομα· κρατιέται στο Script Property
 * SWIM_FILES_FOLDER_ID. null αν δεν βρεθεί. (2.18.1) Ό,τι αρνείται το Google Drive σε ένα βήμα (π.χ. «Access denied: DriveApp» για
 * ένα αρχείο που ανέβηκε από άλλον λογαριασμό) δεν σταματά την αναζήτηση: γράφεται στο notes (αν δοθεί) και συνεχίζει.
 */
function swimFilesFolder_(paths, prefix, notes) {
  var say = function (step, e) { if (notes) notes.push(step + ': ' + swimDriveErr_(e)); };
  var props = swimProps_();
  var known = props.getProperty('SWIM_FILES_FOLDER_ID');
  if (known) {
    try {
      var f0 = DriveApp.getFolderById(known);
      if (f0 && f0.getName() === prefix) return f0;
    } catch (e) { say(swimT_('ο φάκελος που ήταν γνωστός'), e); }
  }
  var folder = null;
  for (var i = 0; i < paths.length && i < 5 && !folder; i++) {
    var p = String(paths[i]);
    if (p.substring(0, p.lastIndexOf('/')) !== prefix) continue;
    var files;
    try {
      files = DriveApp.getFilesByName(p.substring(p.lastIndexOf('/') + 1));
    } catch (e) {
      say(swimT_('αναζήτηση αρχείου της εφαρμογής'), e);
      continue;
    }
    for (var guard = 0; !folder && guard < 20; guard++) {
      var file = null;
      try {
        if (!files.hasNext()) break;
        file = files.next();
        var parents = file.getParents();
        while (parents.hasNext()) {
          var parent = parents.next();
          if (parent.getName() === prefix) { folder = parent; break; }
        }
      } catch (e) {
        say(swimT_('φάκελος ενός αρχείου της εφαρμογής'), e);
        if (!file) break;
      }
    }
  }
  if (!folder) {
    try {
      var it = DriveApp.getFoldersByName(prefix);
      if (it.hasNext()) folder = it.next();
    } catch (e) { say(swimT_('αναζήτηση του φακέλου'), e); }
  }
  if (folder) {
    try { props.setProperty('SWIM_FILES_FOLDER_ID', folder.getId()); } catch (e) { /* μένει όπως ήταν */ }
  }
  return folder;
}

/** (2.18.1) Το μήνυμα ενός σφάλματος του Drive, χωρίς το «Exception: » μπροστά. */
function swimDriveErr_(e) {
  return String(e && e.message ? e.message : e).replace(/^Exception:\s*/, '');
}

/**
 * (2.18.1) Ποιος έχει έναν φάκελο και τι δικαίωμα έχει σε αυτόν ο λογαριασμός που τρέχει το script, για το μήνυμα όταν το Drive δεν
 * δέχεται ένα αρχείο εκεί: « (ο φάκελος ανήκει στο …· ο λογαριασμός του script … έχει: VIEW)». Κενό όταν δεν μαθαίνεται.
 */
function swimFolderWho_(folder) {
  var owner = '', me = '', access = '';
  try { owner = folder.getOwner() ? folder.getOwner().getEmail() : ''; } catch (e) { owner = ''; }
  try { me = Session.getEffectiveUser().getEmail(); } catch (e) { me = ''; }
  try { access = me ? String(folder.getAccess(me)) : ''; } catch (e) { access = ''; }
  var parts = [];
  if (owner) parts.push(swimTF_('ο φάκελος ανήκει στο {0}', owner));
  if (me) parts.push(access ? swimTF_('ο λογαριασμός του script {0} έχει: {1}', me, access) : swimTF_('ο λογαριασμός του script: {0}', me));
  return parts.length ? ' (' + parts.join(' · ') + ')' : '';
}

/**
 * Το PDF στο «Αρχεία Αθλητών/τριων»: μία γραμμή ανά αγώνα (το unique_id της βγαίνει από το id του αγώνα, ώστε ένα νέο PDF του ίδιου
 * αγώνα να αλλάζει την ίδια γραμμή, και τον αθλητή της αν διορθώθηκε), με profile_id = ο αριθμός μητρώου του αθλητή, την ημερομηνία
 * εισαγωγής και την περιγραφή όπως στις άλλες γραμμές, και το αρχείο στον φάκελο των αρχείων της εφαρμογής («…_Files_/»), ώστε να
 * ανοίγει από το KOE App όπως όσα ανεβαίνουν εκεί (χωρίς τον φάκελο: ο σύνδεσμος του PDF στο Drive). Αθλητές χωρίς αριθμό μητρώου της
 * ΚΟΕ (π.χ. διεθνείς) δεν μπαίνουν. Δεν αποτυγχάνει ποτέ το PDF: { ok: true, id, row, updated, link } ή { ok: false, reason, message }.
 */
function swimArchiveReport_(raw, pdf, blob, record) {
  try {
    var race = swimNormalizeRace_(raw);
    if (!blob) return { ok: false, reason: 'pdf', message: swimT_('Το PDF δεν βρέθηκε.') };
    if (!record) {
      return { ok: false, reason: 'registry',
        message: swimT_('Ο αθλητής δεν είναι στο μητρώο της ΚΟΕ (αριθμός μητρώου): το PDF δεν μπήκε στο «Αρχεία Αθλητών/τριων».') };
    }
    var sh = swimFilesSheet_();
    if (!sh) return { ok: false, reason: 'sheet', message: swimT_('Δεν βρέθηκε το φύλλο «Αρχεία Αθλητών/τριων» στο KOE App.') };
    var lastCol = sh.getLastColumn(), lastRow = sh.getLastRow();
    if (lastCol < 1) return { ok: false, reason: 'sheet', message: swimT_('Δεν βρέθηκε το φύλλο «Αρχεία Αθλητών/τριων» στο KOE App.') };
    var header = sh.getRange(1, 1, 1, lastCol).getValues()[0];
    var first = Math.max(2, lastRow - SWIM_FILES_SAMPLE + 1);
    var rows = lastRow >= 2 ? sh.getRange(first, 1, lastRow - first + 1, lastCol).getValues() : [];
    var cols = swimFilesColumns_(header, rows);
    if (cols.uid < 0 || cols.profile < 0 || cols.file < 0) {
      return { ok: false, reason: 'columns', message: swimT_('Το φύλλο «Αρχεία Αθλητών/τριων» δεν έχει τις στήλες unique_id, profile_id και αρχείο.') };
    }

    var label = race.kind === 'training' ? SWIM_FILES_LABELS.training : SWIM_FILES_LABELS.race;
    var labels = [SWIM_FILES_LABELS.race, SWIM_FILES_LABELS.training].map(swimNormText_);
    // Η περιγραφή γραμμένη όπως στις άλλες γραμμές (π.χ. μια τιμή λίστας της εφαρμογής με άλλα κεφαλαία).
    swimColumnSamples_(rows, cols.desc).forEach(function (v) { if (swimNormText_(v) === swimNormText_(label)) label = String(v); });

    // Η γραμμή του αγώνα: όλες οι γραμμές με τα unique_id του (η πρώτη με περιγραφή αναφοράς είναι δική του).
    var allIds = lastRow >= 2 ? sh.getRange(2, cols.uid + 1, lastRow - 1, 1).getValues() : [];
    var descs = lastRow >= 2 && cols.desc >= 0 ? sh.getRange(2, cols.desc + 1, lastRow - 1, 1).getValues() : [];
    var uid = null, row = null;
    for (var n = 0; n < 4 && !uid; n++) {
      var cand = swimFilesUid_(race.id, n), taken = false;
      for (var i = 0; i < allIds.length; i++) {
        if (String(allIds[i][0]).toLowerCase() !== cand) continue;
        var ours = cols.desc < 0 || labels.indexOf(swimNormText_(descs[i][0])) >= 0;
        if (ours) { uid = cand; row = i + 2; } else taken = true;
        break;
      }
      if (!uid && !taken) uid = cand;
    }
    if (!uid) return { ok: false, reason: 'id', message: swimT_('Δεν βρέθηκε ελεύθερος κωδικός για τη γραμμή του αρχείου.') };

    // Το αρχείο: στον φάκελο της εφαρμογής, με όνομα σαν της εφαρμογής (<unique_id>.<στήλη>.<ώρα>.pdf), αλλιώς ο σύνδεσμος στο Drive.
    var paths = swimColumnSamples_(rows, cols.file).filter(function (v) { return typeof v === 'string' && /_Files_\//.test(v); });
    var prefix = paths.length ? String(paths[0]).substring(0, String(paths[0]).lastIndexOf('/'))
      : String(sh.getName()).replace(/\//g, ' ') + '_Files_';
    var part = String(header[cols.file]).trim() || 'File';
    if (paths.length) {
      var m = String(paths[0]).substring(prefix.length + 1).match(/^[^.]+\.(.+)\.\d+\.[^.]+$/);
      if (m) part = m[1];
    }
    var link = pdf && pdf.url ? pdf.url : '';
    // (2.18.1) Ό,τι αρνείται το Drive στον φάκελο της εφαρμογής δεν σταματά την καταχώριση: μπαίνει ο σύνδεσμος του PDF στο Drive, και
    // το μήνυμα λέει τι αρνήθηκε (για να διορθωθεί η αιτία: π.χ. ο φάκελος ή ένα αρχείο του από άλλον λογαριασμό).
    var notes = [];
    var folder = swimFilesFolder_(paths, prefix, notes);
    var now = new Date();
    if (folder) {
      var fileName = uid + '.' + part + '.' + Utilities.formatDate(now, Session.getScriptTimeZone(), 'HHmmss') + '.pdf';
      try {
        var copy = blob.copyBlob ? blob.copyBlob() : blob;
        folder.createFile(copy.setName(fileName));
        link = prefix + '/' + fileName;
      } catch (e) {
        notes.push(swimT_('εγγραφή στον φάκελο') + ': ' + swimDriveErr_(e) + swimFolderWho_(folder));
        folder = null;
      }
    }
    if (!link) {
      return { ok: false, reason: 'folder', message: swimT_('Δεν βρέθηκε ο φάκελος των αρχείων του KOE App.') +
        (notes.length ? ' ' + swimT_('Το Google Drive:') + ' ' + notes.join(' · ') : '') };
    }

    var profileSamples = swimColumnSamples_(rows, cols.profile);
    var numeric = profileSamples.length ? typeof profileSamples[0] === 'number' : typeof record.id === 'number';
    var profile = numeric && /^\d+$/.test(String(record.id).trim()) ? Number(record.id) : String(record.id).trim();
    var date = swimFilesDate_(swimColumnSamples_(rows, cols.date), now);

    var updated = !!row;
    if (!row) {
      row = Math.max(lastRow, 1) + 1;
      // Οι στήλες με τύπους (της γραμμής από πάνω) συνεχίζουν και στη νέα γραμμή.
      if (row > 2) {
        try {
          var formulas = sh.getRange(row - 1, 1, 1, lastCol).getFormulasR1C1()[0];
          formulas.forEach(function (f, c) { if (f) sh.getRange(row, c + 1).setFormulaR1C1(f); });
        } catch (e) { /* χωρίς τύπους */ }
      }
      sh.getRange(row, cols.uid + 1).setValue(uid);
    }
    sh.getRange(row, cols.profile + 1).setValue(profile);
    sh.getRange(row, cols.file + 1).setValue(link);
    if (cols.desc >= 0) sh.getRange(row, cols.desc + 1).setValue(label);
    if (cols.name >= 0) sh.getRange(row, cols.name + 1).setValue(record.name || race.athlete);
    if (cols.date >= 0) {
      var cell = sh.getRange(row, cols.date + 1);
      if (row > 2 && date instanceof Date) {
        try { cell.setNumberFormat(sh.getRange(row - 1, cols.date + 1).getNumberFormat()); } catch (e) { /* όπως είναι */ }
      }
      cell.setValue(date);
    }
    var out = { ok: true, id: uid, row: row, updated: updated, inFolder: !!folder };
    if (!folder && notes.length) {
      out.note = swimT_('Μπήκε με τον σύνδεσμο του PDF στο Drive: ο φάκελος των αρχείων του KOE App δεν το δέχτηκε.') + ' ' +
        swimT_('Το Google Drive:') + ' ' + notes.join(' · ');
    }
    return out;
  } catch (e) {
    return { ok: false, reason: 'error', message: String(e && e.message ? e.message : e) };
  }
}

/**
 * (2.18.1) Από τον επεξεργαστή του Apps Script (στο KOE App): ο φάκελος των αρχείων του «Αρχεία Αθλητών/τριων», όπως τον ψάχνει η
 * καταχώριση ενός PDF, ποιος τον έχει και τι δικαίωμα έχει σε αυτόν ο λογαριασμός του script, και ό,τι αρνήθηκε το Google Drive. Δεν
 * γράφει τίποτα (ούτε αρχείο ούτε γραμμή).
 */
function swimFilesCheck() {
  var title = 'Αρχεία Αθλητών/τριων: έλεγχος του φακέλου';
  var lines = [];
  try {
    var sh = swimFilesSheet_();
    if (!sh) {
      lines.push('Δεν βρέθηκε το φύλλο «' + SWIM_FILES_SHEET + '» σε αυτό το αρχείο.');
    } else {
      var lastCol = sh.getLastColumn(), lastRow = sh.getLastRow();
      var header = lastCol ? sh.getRange(1, 1, 1, lastCol).getValues()[0] : [];
      var first = Math.max(2, lastRow - SWIM_FILES_SAMPLE + 1);
      var rows = lastRow >= 2 && lastCol ? sh.getRange(first, 1, lastRow - first + 1, lastCol).getValues() : [];
      var cols = swimFilesColumns_(header, rows);
      var paths = cols.file >= 0 ? swimColumnSamples_(rows, cols.file).filter(function (v) { return typeof v === 'string' && /_Files_\//.test(v); }) : [];
      var prefix = paths.length ? String(paths[0]).substring(0, String(paths[0]).lastIndexOf('/'))
        : String(sh.getName()).replace(/\//g, ' ') + '_Files_';
      lines.push('Φύλλο: «' + sh.getName() + '», ' + Math.max(0, lastRow - 1) + ' γραμμές· στήλη αρχείου: ' + (cols.file >= 0 ? '«' + header[cols.file] + '»' : 'δεν βρέθηκε'));
      lines.push('Φάκελος της εφαρμογής: «' + prefix + '» (από ' + paths.length + ' διαδρομές των τελευταίων γραμμών)');
      var me = '';
      try { me = Session.getEffectiveUser().getEmail(); } catch (e) { me = ''; }
      lines.push('Ο λογαριασμός του script: ' + (me || '(δεν φαίνεται)'));
      var notes = [];
      var folder = swimFilesFolder_(paths, prefix, notes);
      if (folder) {
        var id = '', url = '';
        try { id = folder.getId(); url = folder.getUrl(); } catch (e) { /* χωρίς */ }
        lines.push('Βρέθηκε: ' + id + (url ? '  ' + url : '') + swimFolderWho_(folder));
      } else {
        lines.push('Ο φάκελος δεν βρέθηκε: η καταχώριση βάζει τον σύνδεσμο του PDF στο Drive.');
      }
      lines.push(notes.length ? 'Το Google Drive αρνήθηκε: ' + notes.join(' · ') : 'Το Google Drive δεν αρνήθηκε τίποτα στην αναζήτηση.');
    }
  } catch (e) {
    lines.push('Σφάλμα: ' + swimDriveErr_(e));
  }
  var text = lines.join('\n');
  swimSay_(title, text);
  return text;
}

// ---------------------------------------------------------------------------------------------
// Analysis (pure functions – no Apps Script services)
// ---------------------------------------------------------------------------------------------

function swimNum_(v) {
  if (v === null || v === undefined || v === '') return null;
  var n = Number(v);
  return isFinite(n) ? n : null;
}

function swimSortedTimes_(arr) {
  var out = [];
  (arr || []).forEach(function (v) {
    var n = swimNum_(v);
    if (n !== null) out.push(n);
  });
  out.sort(function (a, b) { return a - b; });
  return out;
}

function swimNormalizeRace_(raw) {
  var r = raw || {};
  var style = String(r.style || 'fs').toLowerCase();
  if (style === 'medley' || style === 'im') style = 'im';
  if (['fs', 'bk', 'br', 'fly', 'im'].indexOf(style) < 0) style = 'fs';

  // Πισίνα: 50 / 25 ή κείμενο ("25y", "25μ.", "SCY", "SCM", "LCM").
  var poolNum = swimNum_(r.pool);
  if (poolNum === null) {
    var poolText = String(r.pool === undefined || r.pool === null ? '' : r.pool);
    var pm = poolText.match(/\d+/);
    poolNum = pm ? Number(pm[0]) : (swimNormText_(poolText).indexOf('SC') === 0 ? 25 : 50);
  }
  var unit = swimPoolUnit_(r.poolUnit, r.pool);

  var race = {
    id: String(r.id || ''),
    kind: String(r.kind || '') === 'training' ? 'training' : 'race',
    athlete: String(r.athlete || ''),
    athleteId: String(r.athleteId === undefined || r.athleteId === null ? '' : r.athleteId).trim(),
    gender: String(r.gender || ''),
    club: String(r.club || ''),
    category: String(r.category || ''),
    birthYear: String(r.birthYear || ''),
    style: style,
    relay: !!r.relay,
    distance: swimNum_(r.distance) || 0,
    distanceLabel: r.distanceLabel ? String(r.distanceLabel) : '',
    pool: poolNum || 50,
    poolUnit: unit,
    k: unit === 'yd' ? SWIM_YARD : 1,
    competition: String(r.competition || ''),
    location: String(r.location || ''),
    round: String(r.round || ''),
    date: String(r.date || ''),
    video: String(r.video || ''),
    lane: r.lane === undefined || r.lane === null ? '' : String(r.lane),
    checkpoints: [],
    strokes: swimSortedTimes_(r.strokes),
    kicks: swimSortedTimes_(r.kicks),
    breakouts: swimSortedTimes_(r.breakouts),
    feetOff: swimSortedTimes_(r.feetOff),
    entries: swimSortedTimes_(r.entries),
    manual: r.manual || {},
    strokeRounding: r.strokeRounding === undefined || r.strokeRounding === null ? 0.5 : (swimNum_(r.strokeRounding) || 0),
    reference: r.reference && typeof r.reference === 'object' ? r.reference : null,
    // Ο τελικός του αγωνίσματος από το Kinovea (π.χ. οι 8 του ολυμπιακού τελικού).
    finals: swimFinalsPayload_(r.finals),
    compare: r.compare && typeof r.compare === 'object' ? r.compare : {},
    tech: swimNormalizeTech_(r.tech),
    // Αναλύσεις της βιβλιοθήκης (παλιά Excel): χεριές ανά τμήμα αντί για χρόνους χεριών, σκέλος σκυταλοδρομίας, ακύρωση.
    segmentStrokes: swimSegmentStrokes_(r.segmentStrokes),
    strokesPer50: !!r.strokesPer50,
    relayLeg: r.relayLeg ? String(r.relayLeg) : '',
    dq: !!r.dq,
    source: r.source ? String(r.source) : '',
    // Το καρέ του τερματισμού με τα γραφικά του Kinovea (εικόνα στο Drive).
    finalFrame: swimFinalFrame_(r.finalFrame),
    // Τα γραφικά του βίντεο για το report: ο αγώνας απέναντι στον τελικό (εικόνα στο Drive· 2.35.1: όχι πια η κάρτα σύνοψης).
    graphics: swimGraphics_(r.graphics),
    // Τα γραφήματα του report σχεδιασμένα από το Kinovea (εικόνες στο Drive), με το hash των τιμών από τις οποίες σχεδιάστηκαν.
    chartImages: swimChartImages_(r.chartImages)
  };
  // (2.30.0) Οι ζώνες ΔΑΚ με τις οποίες το Kinovea σχεδίασε το στροφόμετρο του βίντεο (null: όπως είναι στο φύλλο «Ζώνες ΔΑΚ»)· μόνο
  // όταν τις στέλνει (ο αγώνας χωρίς αυτές μένει όπως ήταν).
  if (r.dakZones !== undefined) race.dakZones = swimDakZonesNorm_(r.dakZones);
  // (2.33.0) Και οι ζώνες κάθε σκέλους ενός ομαδικού (Kinovea 2.47.0), με τις οποίες σχεδιάστηκε το στροφόμετρο του σκέλους.
  if (Array.isArray(r.legDakZones) && race.relay) race.legDakZones = [0, 1, 2, 3].map(function (i) { return swimDakZonesNorm_(r.legDakZones[i]); });

  // 2.15.0: η αποδέσμευση όπως μαρκαρίστηκε στο βίντεο, όταν στο feetOff είναι ο επίσημος χρόνος αντίδρασης: η πτήση μετριέται
  // από αυτήν (όπως στο Kinovea), αφού η είσοδος είναι κι αυτή χρόνος του βίντεο. Μόνο όταν υπάρχει (ίδιο αντικείμενο αλλιώς).
  var releaseMark = swimNum_(r.releaseMark);
  if (releaseMark !== null) race.releaseMark = releaseMark;
  // (2.36.0) Στις γιάρδες το «15» κάθε μήκους μετριέται στο σημάδι των 15 μ. (Kinovea 2.49.0: mark15 = 16.4042, η θέση του σε yd):
  // οι αποστάσεις, οι ταχύτητες και οι ετικέτες από αυτό (swimPos_). Μόνο όταν το στέλνει (ο αγώνας χωρίς αυτό μένει όπως ήταν).
  var mark15 = swimNum_(r.mark15);
  if (unit === 'yd' && mark15 !== null && mark15 > 10 && mark15 < 20) race.mark15 = mark15;

  var seen = {};
  (r.checkpoints || []).forEach(function (cp) {
    var d = swimNum_(cp && typeof cp === 'object' ? cp.d : cp);
    if (d === null || d <= 0 || seen[d]) return;
    seen[d] = true;
    // 2.15.0: v = ο χρόνος του σημαδιού στο βίντεο, όταν στο σημείο ισχύει επίσημος χρόνος λίγο μακριά από το καρέ του. Ό,τι
    // μετριέται στο βίντεο (χεριές, στροφή, τελευταία χεριά, δελφινισμοί) μετριέται από αυτόν, όπως στο Kinovea (2.9.5b).
    var point = { d: d, t: swimNum_(cp && typeof cp === 'object' ? cp.t : null) };
    var onVideo = swimNum_(cp && typeof cp === 'object' ? cp.v : null);
    if (onVideo !== null) point.v = onVideo;
    race.checkpoints.push(point);
  });
  race.checkpoints.sort(function (a, b) { return a.d - b.d; });

  if (!race.distance && race.checkpoints.length) race.distance = race.checkpoints[race.checkpoints.length - 1].d;
  if (!race.distanceLabel) race.distanceLabel = String(race.distance);

  // (2.28.0) Ομαδικό (Kinovea 2.42.0): οι τέσσερις κολυμβητές του με τον αθλητή τους στο KOE App, και οι αλλαγές του (η επαφή, τα πόδια
  // από τον βατήρα, ο χρόνος, τα στιγμιότυπα που βάζει το Kinovea στο PDF). Μόνο όταν υπάρχουν (ίδιο αντικείμενο αλλιώς).
  var relayLegs = swimRelayLegs_(r.relayLegs);
  if (relayLegs.length) race.relayLegs = relayLegs;
  var relayExchanges = swimRelayExchanges_(r.relayExchanges);
  if (relayExchanges.length) race.relayExchanges = relayExchanges;
  return race;
}

/**
 * (2.28.0) Οι κολυμβητές ενός ομαδικού (Kinovea 2.42.0), με τη σειρά τους: [{ leg (1–4), style, athlete, athleteId (unique_id του KOE
 * App, κενό για όνομα μόνο), gender, club, category, birthYear, match ("code", "name", "chosen", ""), official (ο επίσημος χρόνος του
 * σκέλους), officialExchange (η επίσημη αλλαγή του· του 1ου η αντίδραση) }].
 */
function swimRelayLegs_(list) {
  if (!Array.isArray(list)) return [];
  var text = function (v) { return String(v === null || v === undefined ? '' : v).trim(); };
  var out = [];
  list.forEach(function (l) {
    if (!l || typeof l !== 'object') return;
    var leg = swimNum_(l.leg);
    if (leg === null || leg < 1 || leg > 4 || Math.round(leg) !== leg || out.some(function (x) { return x.leg === leg; })) return;
    out.push({ leg: leg, style: text(l.style).toLowerCase(), athlete: text(l.athlete).substring(0, 80), athleteId: text(l.athleteId),
      gender: text(l.gender), club: text(l.club), category: text(l.category), birthYear: text(l.birthYear), match: text(l.match),
      official: swimNum_(l.official), officialExchange: swimNum_(l.officialExchange) });
  });
  out.sort(function (a, b) { return a.leg - b.leg; });
  return out;
}

/**
 * (2.28.0) Οι αλλαγές ενός ομαδικού όπως τις μέτρησε το Kinovea 2.42.0: [{ n (1–3), wall, touch, feetOff, ex, official, touchSnap,
 * offSnap, entry, entryDist }]· τα στιγμιότυπα (τα id τους) τα βάζει το Kinovea στις σελίδες του PDF ({{SNAP:id}}). (2.32.0, Kinovea
 * 2.46.0) entry: η είσοδος του κεφαλιού του επόμενου (χρόνος αγώνα), entryDist: η απόστασή της από τον τοίχο (0–10 μ.).
 */
function swimRelayExchanges_(list) {
  if (!Array.isArray(list)) return [];
  var id = function (v) { var s = String(v === null || v === undefined ? '' : v).trim(); return /^[0-9A-Za-z_\-]{1,64}$/.test(s) ? s : ''; };
  var out = [];
  list.forEach(function (x) {
    if (!x || typeof x !== 'object') return;
    var n = swimNum_(x.n);
    if (n === null || n < 1 || n > 3 || Math.round(n) !== n || out.some(function (o) { return o.n === n; })) return;
    // (2.32.0, Kinovea 2.46.0) Η είσοδος του κεφαλιού του επόμενου (χρόνος αγώνα) και η απόστασή της από τον τοίχο της αλλαγής.
    var entryDist = swimNum_(x.entryDist);
    out.push({ n: n, wall: swimNum_(x.wall), touch: swimNum_(x.touch), feetOff: swimNum_(x.feetOff), ex: swimNum_(x.ex),
      official: swimNum_(x.official), touchSnap: id(x.touchSnap), offSnap: id(x.offSnap), entry: swimNum_(x.entry),
      entryDist: entryDist !== null && entryDist > 0 && entryDist <= 10 ? entryDist : null });
  });
  out.sort(function (a, b) { return a.n - b.n; });
  return out;
}

/**
 * Οι φιναλίστ του τελικού του αγωνίσματος, όπως τους στέλνει το Kinovea από το αρχείο τελικών του υπολογιστή του αναλυτή
 * (π.χ. οι 8 του ολυμπιακού τελικού): { label, source, swimmers: [{ rank, name, times: [{ d, t }] }] }, αλλιώς null.
 */
function swimFinalsPayload_(raw) {
  if (!raw || typeof raw !== 'object' || !Array.isArray(raw.swimmers)) return null;
  var swimmers = raw.swimmers.slice(0, 8).map(function (s) {
    if (!s || typeof s !== 'object') return null;
    var times = (Array.isArray(s.times) ? s.times : []).map(function (p) {
      return { d: swimNum_(p && p.d), t: swimNum_(p && p.t) };
    }).filter(function (p) { return p.d !== null && p.d > 0 && p.t !== null && p.t > 0; });
    return times.length ? { rank: swimNum_(s.rank), name: String(s.name || '').substring(0, 60), times: times } : null;
  }).filter(function (s) { return s; });
  if (swimmers.length < 2) return null;
  var text = function (v, n) { return String(v === null || v === undefined ? '' : v).substring(0, n || 40); };
  var metrics = (Array.isArray(raw.metrics) ? raw.metrics : []).slice(0, 200).map(function (m) {
    if (!m || typeof m !== 'object' || !m.label) return null;
    return { group: text(m.group, 40), label: text(m.label, 60), athlete: text(m.athlete), rank: text(m.rank, 10), winner: text(m.winner),
      mean: text(m.mean), best: text(m.best), diff: text(m.diff, 20) };
  }).filter(function (m) { return m; });
  return { label: String(raw.label || 'Τελικός').substring(0, 80), source: String(raw.source || '').substring(0, 120), swimmers: swimmers, metrics: metrics };
}

/**
 * Ο αγώνας ανάμεσα στους φιναλίστ του τελικού του αγωνίσματος, τιμή προς τιμή όπως στο Kinovea (εκκίνηση, 15μ., περάσματα,
 * στροφές, τελευταία 5μ., χεριές, συχνότητα, μήκος κύκλου): ο αθλητής, η θέση του, ο νικητής, ο μέσος όρος, ο καλύτερος και η
 * διαφορά από τον νικητή. Οι τιμές γράφονται στο layout.inputs.blocks (αλλάζουν χωρίς ανακατασκευή του φύλλου).
 */
function swimLayoutFinalsMetrics_(L) {
  var g = L.g, race = L.race, cur = L.cur;
  var fm = race.finals && race.finals.metrics ? race.finals.metrics : [];
  if (!fm.length) return;
  var put = function (r, c, v) { L.layout.inputs.blocks.push({ r: r, c: c, values: [[v]] }); };
  // Σε όλο το πλάτος (A-O), με ενωμένα κελιά: η ετικέτα της τιμής και οι τιμές με τις μονάδες τους χωρούν χωρίς να κόβονται.
  var cols = [[1, 1, 'Φάση'], [2, 4, 'Τιμή'], [5, 6, 'Αθλητής'], [7, 7, 'Θέση'], [8, 9, 'Νικητής'], [10, 11, 'Μέσος όρος'],
    [12, 13, 'Καλύτερος'], [14, 15, 'Από τον νικητή']];
  var span = function (r, a, b, v, fmt) {
    g.set(r, a, v, fmt);
    for (var c = a + 1; c <= b; c++) g.set(r, c, '', fmt);
    if (b > a) g.merge(r, a, r, b);
  };
  cur = swimKeep_(L, cur, 'finalsMetrics');
  g.section(cur, swimT_('Ο αγώνας ανάμεσα στους φιναλίστ: ') + swimL_(race.finals.label) + ' (' + race.finals.swimmers.length + ')', L.LAST);
  cur++;
  var head = { bg: SWIM_COLORS.header, color: SWIM_COLORS.headerText, bold: true, wrap: true, align: 'center', valign: 'middle', size: 8 };
  cols.forEach(function (col) { span(cur, col[0], col[1], swimT_(col[2]), head); });
  g.rowHeights[cur] = 30;
  var first = cur + 1;
  fm.forEach(function (m, i) {
    var r = first + i;
    // Οι τιμές του Kinovea στα ελληνικά ("Στροφή 50μ.", "52.5 κύκλοι/λ.") στη γλώσσα του report.
    var vals = [m.group, m.label, m.athlete, m.rank, m.winner, m.mean, m.best, m.diff].map(swimL_);
    cols.forEach(function (col, j) {
      var fmt = swimF_('@', j < 2 ? 'label' : 'auto');
      if (j === 2 || j === 3) fmt.bold = true;
      span(r, col[0], col[1], '', fmt);
      put(r, col[0], vals[j] || '');
    });
  });
  var last = first + fm.length - 1;
  g.box(cur, 1, last, L.LAST);
  swimKeepEnd_(L, 'finalsMetrics', last, first + 2);
  L.cur = last + 2;
}

/**
 * Τα γραφικά του βίντεο από το Kinovea: { summary: fileId, versus: fileId } (μόνο όσα έχουν εικόνα στο Drive). Δέχεται τη λίστα
 * του Kinovea [{ id, fileId }] και τη μορφή του αγώνα όπως κρατιέται στο ευρετήριο (για τα PDF από το μενού).
 */
function swimGraphics_(raw) {
  var out = {};
  if (raw && typeof raw === 'object' && !Array.isArray(raw)) {
    raw = Object.keys(raw).map(function (k) { return { id: k, fileId: raw[k] }; });
  }
  (Array.isArray(raw) ? raw : []).forEach(function (x) {
    if (!x || typeof x !== 'object') return;
    var id = String(x.id || ''), fileId = swimDriveId_(x.fileId);
    // (2.35.1) Όχι η κάρτα σύνοψης («summary»), ούτε από ένα Kinovea πριν από την 2.48.1 που τη στέλνει.
    if ((id === 'versus' || id === 'panel-start' || id === 'panel-turn') && fileId) out[id] = fileId;
  });
  return out;
}

/**
 * Τα γραφήματα που σχεδίασε το Kinovea: { "chart-…": { fileId, hash } } (μόνο με έγκυρο id του Drive). Το hash είναι των τιμών
 * και των ρυθμίσεων του γραφήματος (swimChartData_) τη στιγμή που σχεδιάστηκε: αν άλλαξαν, μπαίνει γράφημα του Google.
 */
function swimChartImages_(raw) {
  var out = {};
  // Και η μορφή του ευρετηρίου { "chart-…": { fileId, hash } } (ο αγώνας όπως κρατιέται, για τα PDF από το μενού).
  if (raw && typeof raw === 'object' && !Array.isArray(raw)) {
    raw = Object.keys(raw).map(function (k) { var v = raw[k] || {}; return { id: k, fileId: v.fileId, hash: v.hash }; });
  }
  (Array.isArray(raw) ? raw : []).slice(0, 60).forEach(function (x) {
    if (!x || typeof x !== 'object') return;
    var id = String(x.id || ''), fileId = swimDriveId_(x.fileId), hash = String(x.hash || '');
    if (/^chart-[0-9a-f]{8}$/.test(id) && fileId && /^[0-9a-f]{8}$/.test(hash)) out[id] = { fileId: fileId, hash: hash };
  });
  return out;
}

/** { fileId, t }: το τελικό καρέ του Kinovea (t: χρόνος του καρέ από το σήμα), αλλιώς null. */
function swimFinalFrame_(raw) {
  if (!raw || typeof raw !== 'object') return null;
  var id = swimDriveId_(raw.fileId);
  return id ? { fileId: id, t: swimNum_(raw.t) } : null;
}

/** { "15": 3, "25": 7.5, … }: χεριές του τμήματος που τελειώνει σε κάθε σημείο (αριθμοί ≥ 0), αλλιώς null. */
function swimSegmentStrokes_(raw) {
  if (!raw || typeof raw !== 'object') return null;
  var out = {}, any = false;
  Object.keys(raw).forEach(function (k) {
    var d = swimNum_(k), n = swimNum_(raw[k]);
    if (d === null || d <= 0 || n === null || n < 0) return;
    out[String(d)] = n;
    any = true;
  });
  return any ? out : null;
}

/** Μονάδα της πισίνας: 'yd' για γιάρδες (π.χ. "25y", "SCY", "yd"), αλλιώς 'm'. */
function swimPoolUnit_(unit, pool) {
  var u = swimNormText_(unit) + ' ' + swimNormText_(pool);
  return /(^|[^A-ZΑ-Ω])(Y|YD|YDS|YARD|YARDS|SCY|ΓΙΑΡΔ|ΓΙΑΡΝΤ)/.test(u) ? 'yd' : 'm';
}

/** "μ." ή "yd" για τις ετικέτες αποστάσεων ("m" στο αγγλικό report). */
function swimUnitLabel_(race) {
  return race && race.poolUnit === 'yd' ? 'yd' : swimT_('μ.');
}

/**
 * (2.36.0) Η θέση ενός σημείου ελέγχου d στην πισίνα (σε μονάδες της πισίνας). Στις γιάρδες, με το mark15 του Kinovea (2.49.0), το «15»
 * κάθε μήκους (15, 40, 65 …) είναι το σημάδι των 15 μ. στα 16.4 yd: εκεί μετρήθηκε ο χρόνος του. Σε όλες τις άλλες πισίνες, και στις
 * γιάρδες χωρίς mark15 (μια ανάλυση πριν από αυτό), d.
 */
function swimPos_(race, d) {
  var m = race && race.poolUnit === 'yd' ? race.mark15 : undefined;
  if (m === undefined || m === null || !isFinite(m) || !(race.pool > 0)) return d;
  var off = d - Math.floor((d + 1e-9) / race.pool) * race.pool;
  return Math.abs(off - 15) < 1e-9 ? d - 15 + m : d;
}

/** (2.36.0) Το σημάδι των 15 μ. στις γιάρδες (mark15 του Kinovea 2.49.0): οι αποστάσεις και η συχνότητα του μήκους (swimAnalyze_). */
function swimYdMark_(race) {
  return swimPos_(race, 15) !== 15;
}

/** (2.36.0) Η ετικέτα ενός σημείου ελέγχου: «16.4» (41.4, 66.4 …) για το σημάδι των 15 μ. στις γιάρδες, αλλιώς ο αριθμός του. */
function swimDLabel_(race, d) {
  var p = swimPos_(race, d);
  return p === d ? String(d) : (Math.round(p * 10) / 10).toFixed(1);
}

/**
 * (2.36.0) Ένα κείμενο με το «15» της εκκίνησης ή της στροφής («0-15», «+15yd», «-5/+15», «έξοδος → 15») με το σημάδι των 15 μ. στις
 * γιάρδες («0-16.4», «+16.4yd» …). Όπως είναι σε όλες τις άλλες πισίνες.
 */
function swimMark15Text_(race, s) {
  if (!swimYdMark_(race)) return s;
  var lab = swimDLabel_(race, 15);
  return String(s).replace(/(^|[^0-9.,])15(?![0-9]|[.,][0-9])/g, function (all, pre) { return pre + lab; });
}

/** "50μ.", "25μ.", "25yd" (η τιμή της στήλης Πισίνα)· shown: στη γλώσσα του report ("50m"). */
function swimPoolLabel_(race, shown) {
  return race.pool + (race.poolUnit === 'yd' ? 'yd' : (shown ? swimT_('μ.') : 'μ.'));
}

/** Τεχνική ανάλυση (εκκινήσεις, στροφές): σημάδια σε δευτερόλεπτα, γωνίες, στιγμιότυπα. */
function swimNormalizeTech_(raw) {
  var t = raw && typeof raw === 'object' ? raw : {};
  var tech = {
    phases: [],
    angles: [],
    snapshots: [],
    values: t.values && typeof t.values === 'object' ? t.values : {}
  };
  (t.phases || []).forEach(function (p) {
    if (!p || typeof p !== 'object') return;
    var phase = {
      id: String(p.id || ''), kind: p.kind === 'turn' ? 'turn' : 'start', wall: swimNum_(p.wall) || 0,
      attempt: swimNum_(p.attempt) || 0, origin: swimNum_(p.origin), label: String(p.label || ''),
      values: p.values && typeof p.values === 'object' ? p.values : {}
    };
    // 2.27.0: η είσοδος του κεφαλιού (Kinovea 2.41.0)· μόνο όταν είναι (οι αναλύσεις πριν από αυτό μένουν όπως ήταν).
    if (p.entryHead === true) phase.entryHead = true;
    tech.phases.push(phase);
  });
  (t.angles || []).forEach(function (a) {
    if (!a || typeof a !== 'object') return;
    var deg = swimNum_(a.deg);
    if (deg === null) return;
    tech.angles.push({ id: String(a.id || ''), name: String(a.name || 'Γωνία'), t: swimNum_(a.t), deg: deg, phase: String(a.phase || '') });
  });
  (t.snapshots || []).forEach(function (s) {
    if (!s || typeof s !== 'object') return;
    var snap = {
      id: String(s.id || ''), t: swimNum_(s.t), phase: String(s.phase || ''), stage: String(s.stage || ''), event: String(s.event || ''),
      comment: String(s.comment || ''), fileId: String(s.fileId || ''),
      eliteFileId: String(s.eliteFileId || ''), eliteLabel: String(s.eliteLabel || ''), eliteComment: String(s.eliteComment || '')
    };
    // 2.16.0: οι διαστάσεις της εικόνας, όταν τις στέλνει το Kinovea (τα στιγμιότυπα μιας ομάδας οθονών δεν είναι 16:9): το μέγεθός
    // της στη σελίδα.
    var sw = swimNum_(s.w), sh = swimNum_(s.h);
    if (sw > 0 && sh > 0) { snap.w = sw; snap.h = sh; }
    tech.snapshots.push(snap);
  });
  // 2.13.0: οι αξιολογήσεις με τα φύλλα κριτηρίων (τα κείμενα κάθε φύλλου μία φορά, στη γλώσσα της ανάλυσης).
  var sheets = {};
  if (t.sheets && typeof t.sheets === 'object') {
    Object.keys(t.sheets).forEach(function (id) {
      var sh = t.sheets[id];
      if (!sh || typeof sh !== 'object') return;
      var groups = [];
      (sh.groups || []).forEach(function (gr) {
        if (!gr || typeof gr !== 'object') return;
        var items = [];
        (gr.items || []).forEach(function (x) {
          if (!x || typeof x !== 'object' || !x.key) return;
          items.push({ n: String(x.n || ''), key: String(x.key), text: String(x.text || ''), level: String(x.level || ''),
            cue: String(x.cue || ''), target: String(x.target || '') });
        });
        if (items.length) groups.push({ label: String(gr.label || ''), items: items });
      });
      if (groups.length) sheets[String(id)] = { title: swimNoBrand_(sh.title), source: swimNoBrand_(sh.source), scored: sh.scored !== false, groups: groups };
    });
  }
  var evals = [];
  (t.evals || []).forEach(function (e) {
    if (!e || typeof e !== 'object' || !sheets[String(e.sheet || '')]) return;
    var scores = {};
    if (e.scores && typeof e.scores === 'object') {
      Object.keys(e.scores).forEach(function (k) {
        var sc = e.scores[k];
        if (!sc || typeof sc !== 'object') return;
        var v = swimNum_(sc.v);
        scores[k] = { v: v === null ? null : (v > 0 ? 1 : v < 0 ? -1 : 0), a: sc.a ? 1 : 0, m: String(sc.m || ''), f: String(sc.f || '') };
      });
    }
    var lv = e.level && typeof e.level === 'object'
      ? { label: String(e.level.label || ''), value: swimNum_(e.level.value), text: String(e.level.text || ''), level: swimNum_(e.level.level), levels: swimNum_(e.level.levels) }
      : null;
    evals.push({ id: String(e.id || ''), phase: String(e.phase || ''), phaseLabel: String(e.phaseLabel || ''), phaseKind: e.phaseKind === 'turn' ? 'turn' : 'start',
      sheet: String(e.sheet), date: String(e.date || ''), notes: String(e.notes || ''), scores: scores, level: lv });
  });
  // Μόνο όταν υπάρχουν: τα report χωρίς αξιολογήσεις μένουν όπως ήταν (ίδιες υπογραφές).
  if (evals.length) {
    tech.sheets = sheets;
    tech.evals = evals;
  }
  return tech;
}

function swimStyleAt_(race, dEnd) {
  if (race.style !== 'im') return race.style;
  var order = race.relay ? SWIM_MEDLEY_RELAY_ORDER : SWIM_IM_ORDER;
  var leg = race.distance / 4;
  if (!(leg > 0)) return 'fs';
  var idx = Math.floor((dEnd - 1e-6) / leg);
  if (idx < 0) idx = 0;
  if (idx > 3) idx = 3;
  return order[idx];
}

/** Πατήματα ανά κύκλο: ελεύθερο/ύπτιο μετράμε κάθε χέρι (2 ανά κύκλο), πεταλούδα/πρόσθιο 1. */
function swimPressesPerCycle_(style) {
  return (style === 'fs' || style === 'bk') ? 2 : 1;
}

function swimRound_(x, step) {
  if (x === null || x === undefined) return null;
  if (!(step > 0)) return Math.round(x * 100) / 100;
  return Math.round(x / step + 1e-9) * step;
}

function swimFixed_(x, digits) {
  if (x === null || x === undefined || !isFinite(x)) return null;
  var f = Math.pow(10, digits);
  return Math.round(x * f) / f;
}

/** Πλήθος στοιχείων <= t σε ταξινομημένο πίνακα. */
function swimUpperBound_(arr, t) {
  var lo = 0, hi = arr.length;
  while (lo < hi) {
    var mid = (lo + hi) >> 1;
    if (arr[mid] <= t) lo = mid + 1; else hi = mid;
  }
  return lo;
}

function swimHasBarrier_(barriers, a, b) {
  for (var i = 0; i < barriers.length; i++) {
    if (barriers[i] > a && barriers[i] < b) return true;
  }
  return false;
}

/**
 * Σωρευτικός αριθμός χεριών τη στιγμή t, με γραμμική παρεμβολή ανάμεσα σε δύο πατήματα
 * (έτσι προκύπτουν οι "μισές" χεριές στα σημεία ελέγχου). Δεν γίνεται παρεμβολή πάνω από
 * στροφή (τοίχο), γιατί εκεί ο κολυμβητής είναι στη στροφή / κάτω από το νερό.
 */
function swimCumulativeStrokes_(strokes, barriers, t) {
  var k = swimUpperBound_(strokes, t);
  if (k === 0 || k === strokes.length) return k;
  var a = strokes[k - 1], b = strokes[k];
  if (b <= a || swimHasBarrier_(barriers, a, b)) return k;
  return k + (t - a) / (b - a);
}

/**
 * 2.11.0: συχνότητα (κύκλοι/λεπτό) από τους χρόνους των χεριών στο [from, to]: ο μέσος χρόνος ενός ολόκληρου κύκλου, από ένα
 * πάτημα στο ppc-οστό επόμενο (στο ελεύθερο και στο ύπτιο το ίδιο χέρι), χωρίς τοίχο ανάμεσα. null χωρίς ολόκληρο κύκλο.
 */
function swimCycleRate_(strokes, barriers, from, to, ppc) {
  var sum = 0, cnt = 0;
  for (var j = 0; j + ppc < strokes.length; j++) {
    var a = strokes[j], b = strokes[j + ppc];
    if (a < from - 1e-9) continue;
    if (b > to + 1e-9) break;
    if (swimHasBarrier_(barriers, a, b)) continue;
    sum += b - a;
    cnt++;
  }
  return cnt > 0 && sum > 0 ? 60 * cnt / sum : null;
}

/**
 * 2.11.0: ισχύει η συχνότητα από τους χρόνους των χεριών: οι χεριές του τμήματος είναι αυτές των χρόνων (auto, ως 0.25: όχι
 * διορθωμένες) και η συχνότητα δίνει στον χρόνο του τμήματος τις χεριές του ως 0.75 χεριά.
 */
function swimSrMatches_(rate, segTime, ppc, strokes, auto) {
  return rate !== null && rate !== undefined && isFinite(rate) && segTime > 0 && strokes > 0 &&
    auto !== null && auto !== undefined && Math.abs(strokes - auto) <= 0.25 &&
    Math.abs(rate * segTime / 60 * ppc - strokes) <= 0.75;
}

/**
 * (2.36.0) Γιάρδες: ισχύει η συχνότητα από όλους τους κύκλους του μήκους όσο οι χεριές του τμήματος είναι αυτές των χρόνων (auto, ως
 * 0.25: όχι διορθωμένες από τον αναλυτή).
 */
function swimSrLengthMatches_(rate, strokes, auto) {
  return rate !== null && rate !== undefined && isFinite(rate) && rate > 0 && strokes > 0 &&
    auto !== null && auto !== undefined && Math.abs(strokes - auto) <= 0.25;
}

/**
 * 2.11.0: ο τύπος της συχνότητας ενός τμήματος (στήλη I, γραμμή r): η συχνότητα από τους χρόνους των χεριών (row.srExact) και οι
 * χεριές τους (row.strokesAuto), γραμμένες μέσα στον τύπο, όσο οι χεριές της στήλης H είναι αυτές (όχι διορθωμένες) και συμφωνούν
 * με τη συχνότητα στον χρόνο της στήλης K (όπως το swimSrMatches_)· αλλιώς χεριές ÷ χρόνο. Έτσι μια διόρθωση των χεριών και στο
 * φύλλο δίνει μόνη της τη συχνότητα από τις χεριές. Χωρίς χρόνους χεριών ο τύπος είναι ο ίδιος με πριν.
 */
function swimSrFormula_(r, row) {
  var H = 'H' + r, K = 'K' + r, two = 'OR(N' + r + '="fs",N' + r + '="bk")';
  var byStrokes = 'IF(' + two + ',' + H + '/2,' + H + ')*60/' + K;
  var t = row ? row.srExact : null, n = row ? row.strokesAuto : null;
  var body = byStrokes;
  if (t !== null && t !== undefined && isFinite(t) && t > 0 && n !== null && n !== undefined && isFinite(n)) {
    var tv = swimFixed_(t, 4);
    // (2.36.0) Γιάρδες: η συχνότητα του μήκους όσο οι χεριές της στήλης H είναι αυτές των χρόνων (swimSrLengthMatches_).
    if (row.srLength) body = 'IF(ABS(' + H + '-' + swimFixed_(n, 2) + ')<=0.25,' + tv + ',' + byStrokes + ')';
    else body = 'IF(AND(ABS(' + H + '-' + swimFixed_(n, 2) + ')<=0.25,ABS(' + tv + '*' + K + '/60*IF(' + two + ',2,1)-' + H + ')<=0.75),' + tv + ',' + byStrokes + ')';
  }
  return '=IF(OR(' + H + '="",' + H + '=0,' + K + '=""),"",' + body + ')';
}

function swimFirst_(arr, pred) {
  for (var i = 0; i < arr.length; i++) if (pred(arr[i])) return arr[i];
  return null;
}

function swimLast_(arr, pred) {
  for (var i = arr.length - 1; i >= 0; i--) if (pred(arr[i])) return arr[i];
  return null;
}

function swimAnalyze_(race) {
  var pool = race.pool;
  var dist = race.distance;
  var k = race.k || 1;
  var yards = race.poolUnit === 'yd';
  var warnings = [];

  var rows = race.checkpoints.map(function (cp) {
    var row = { d: cp.d, t: cp.t };
    if (cp.v !== null && cp.v !== undefined) row.v = cp.v;
    return row;
  });
  var onVideo = function (row) { return row.v !== undefined ? row.v : row.t; };
  var timeAt = {};
  // 2.15.0: videoAt = ο χρόνος κάθε σημείου στο βίντεο (το σημάδι, αλλιώς ο χρόνος του): τα τμήματα και οι ταχύτητες με τους χρόνους
  // των σημείων (και τους επίσημους), ό,τι μετριέται στο βίντεο ανάμεσα στα καρέ των σημείων (όπως το Kinovea).
  var videoAt = {};
  rows.forEach(function (row) {
    if (row.t !== null) timeAt[row.d] = row.t;
    if (onVideo(row) !== null) videoAt[row.d] = onVideo(row);
  });

  var turnWalls = [];
  for (var w = pool; w < dist - 1e-9; w += pool) turnWalls.push(w);
  var barriers = [];
  turnWalls.forEach(function (wall) { if (videoAt[wall] !== undefined) barriers.push(videoAt[wall]); });
  barriers.sort(function (a, b) { return a - b; });

  var hasStrokes = race.strokes.length > 0;
  var step = race.strokeRounding;
  // (2.36.0) Η θέση κάθε σημείου στην πισίνα: στις γιάρδες με το mark15 το «15» κάθε μήκους στα 16.4 yd (swimPos_), αλλιώς d.
  var P = function (d) { return swimPos_(race, d); };
  var ydMark = swimYdMark_(race);

  // ---- Σημεία ελέγχου / τμήματα
  var lastT = null;
  rows.forEach(function (row, i) {
    row.prevD = i === 0 ? 0 : rows[i - 1].d;
    var tPrev = i === 0 ? 0 : rows[i - 1].t;
    row.style = swimStyleAt_(race, row.d);
    row.ppc = swimPressesPerCycle_(row.style);
    var lastWall = Math.floor((row.prevD + 1e-9) / pool) * pool;
    var nextWall = lastWall + pool;
    row.isSwim = row.prevD >= lastWall + 15 - 1e-9;                      // χωρίς εκκίνηση/στροφή
    row.isFree = row.isSwim && row.d <= nextWall - 5 + 1e-9;              // καθαρή κολύμβηση (ειδικοί τομείς)
    row.isWall = Math.abs(row.d / pool - Math.round(row.d / pool)) < 1e-9;

    // Ταχύτητες σε m/s (στις γιάρδες και σε yd/s).
    row.segTime = (row.t !== null && tPrev !== null) ? row.t - tPrev : null;
    row.vel = row.segTime !== null && row.segTime > 0 ? (P(row.d) - P(row.prevD)) * k / row.segTime : null;
    row.velYd = yards && row.segTime !== null && row.segTime > 0 ? (P(row.d) - P(row.prevD)) / row.segTime : null;
    row.avgVel = row.t !== null && row.t > 0 ? P(row.d) * k / row.t : null;

    if (row.t !== null) {
      if (lastT !== null && row.t <= lastT) warnings.push(swimTF_('Ο χρόνος στα {0} δεν είναι μεγαλύτερος από τον προηγούμενο.', swimDLabel_(race, row.d) + swimUnitLabel_(race)));
      lastT = row.t;
    }

    row.strokes = null;
    row.srExact = null;
    var vPrev = i === 0 ? 0 : onVideo(rows[i - 1]);
    var vRow = onVideo(row);
    if (hasStrokes && vRow !== null && vPrev !== null) {
      var nA = swimRound_(swimCumulativeStrokes_(race.strokes, barriers, vPrev), step);
      var nB = swimRound_(swimCumulativeStrokes_(race.strokes, barriers, vRow), step);
      row.strokes = Math.max(0, swimRound_(nB - nA, step > 0 ? step : 0));
      // Ύπτιο μετά την εκκίνηση: η πρώτη χεριά είναι αυτή που φέρνει τον αθλητή στην επιφάνεια (η ανάδυση)· τα φύλλα των
      // αναλυτών μετρούν από την επόμενη (όπως και το Kinovea).
      if (i === 0 && row.style === 'bk' && race.strokes[0] <= vRow) row.strokes = Math.max(0, row.strokes - 1);

      // 2.11.0: η συχνότητα από τους χρόνους των χεριών με ολόκληρους κύκλους (στο ελεύθερο και στο ύπτιο από ένα χέρι στο
      // ίδιο χέρι), ώστε η διαφορά ανάμεσα στα δύο χέρια να μην αλλάζει την τιμή.
      row.srExact = swimCycleRate_(race.strokes, barriers, vPrev, vRow, row.ppc);
      // (2.36.0) Στις γιάρδες (mark15) η συχνότητα της καθαρής κολύμβησης από όλους τους κύκλους του μήκους, από τον τοίχο (ή το σήμα)
      // ως τον επόμενο τοίχο: τα 16.4–20 yd έχουν μόνο 1–2 χεριές. Χωρίς τους χρόνους των δύο τοίχων όπως στα μέτρα (του τμήματος).
      if (ydMark && row.isFree) {
        var wA = lastWall === 0 ? 0 : videoAt[lastWall], wB = videoAt[nextWall];
        var lenRate = wA !== undefined && wB !== undefined ? swimCycleRate_(race.strokes, barriers, wA, wB, row.ppc) : null;
        if (lenRate !== null) {
          row.srExact = lenRate;
          row.srLength = true;
        }
      }
    }
    // Χεριές ανά τμήμα όπως γράφτηκαν: αναφορές χωρίς πατήματα (π.χ. από το Excel) ή αριθμοί που επιβεβαίωσε / διόρθωσε
    // ο αναλυτής στο Kinovea σε κάθε πέρασμα. Έχουν προτεραιότητα από το μέτρημα των πατημάτων.
    row.strokesTyped = false;
    row.strokesAuto = row.strokes;   // 2.11.0: οι χεριές από τους χρόνους των χεριών (πριν από τη διόρθωση του αναλυτή)
    if (race.segmentStrokes && race.segmentStrokes[row.d] !== undefined && race.segmentStrokes[row.d] !== null && row.t !== null) {
      row.strokes = race.segmentStrokes[row.d];
      row.strokesTyped = true;
    }

    // Συχνότητα και μήκος χεριάς μόνο στην καθαρή κολύμβηση (15μ. μετά τον τοίχο έως 5μ. πριν τον επόμενο),
    // όπως στα φύλλα αγώνων του Excel: στα τελευταία 5μ. υπάρχει γλίστρημα και η αρχή της στροφής / του τερματισμού,
    // και στα 0-15μ. / +15μ. η υποβρύχια φάση, οπότε εκεί οι τιμές δεν είναι συχνότητα / μήκος χεριάς κολύμβησης.
    row.sr = (row.isFree && row.strokes && row.segTime > 0) ? (row.strokes / row.ppc) * 60 / row.segTime : null;
    // 2.11.0: μία συχνότητα. Από τους χρόνους των χεριών όπου οι χεριές του τμήματος είναι αυτές των χρόνων (όχι διορθωμένες από τον
    // αναλυτή) και συμφωνούν μαζί τους (οι χεριές που δίνει η συχνότητα στον χρόνο του τμήματος απέχουν ως 0.75 χεριά)· αλλιώς
    // χεριές ÷ χρόνο: η διόρθωση του αναλυτή, πατήματα που λείπουν ή είναι διπλά. Ο ίδιος κανόνας στον τύπο της στήλης I
    // (swimSrFormula_) και στο Kinovea.
    // (2.36.0) Η συχνότητα του μήκους (γιάρδες) όσο οι χεριές του τμήματος είναι αυτές των χρόνων (όχι διορθωμένες από τον αναλυτή)·
    // αλλιώς χεριές ÷ χρόνο, όπως στα μέτρα (ο ίδιος κανόνας στον τύπο της στήλης I).
    row.srTimes = row.sr !== null && (row.srLength ? swimSrLengthMatches_(row.srExact, row.strokes, row.strokesAuto)
      : swimSrMatches_(row.srExact, row.segTime, row.ppc, row.strokes, row.strokesAuto));
    if (row.srTimes) row.sr = row.srExact;
    // 2.19.0: το μήκος κύκλου από την ταχύτητα και τη συχνότητα του τμήματος (ταχύτητα × 60 ÷ συχνότητα), η απόσταση ανά χεριά το
    // μισό του στο ελεύθερο / ύπτιο. Με τη συχνότητα από χεριές ÷ χρόνο είναι ο ίδιος αριθμός με τα μέτρα ÷ χεριές· με τη συχνότητα
    // από τους χρόνους των χεριών δεν εξαρτάται από το πού έπεσε η μισή χεριά (στα 10μ. έπαιρνε μόνο 2,22 / 2,00 / 1,82).
    row.sl = (row.sr !== null && row.sr > 0 && row.vel !== null) ? row.vel * 60 / row.sr : null;
    row.dps = row.sl !== null ? row.sl / row.ppc : null;
    row.dpsYd = yards && row.dps !== null ? row.dps / k : null;
    row.slYd = yards && row.sl !== null ? row.sl / k : null;
  });

  // ---- Εκκίνηση
  var firstWallT = barriers.length ? barriers[0] : Infinity;
  var start = {
    blockTime: swimFirst_(race.feetOff, function (t) { return t > 0 && t < firstWallT; }),
    entryTime: swimFirst_(race.entries, function (t) { return t > 0 && t < firstWallT; }),
    breakout: swimFirst_(race.breakouts, function (t) { return t > 0 && t < firstWallT; }),
    kicks: null
  };
  start.underwaterTime = start.breakout;
  // 2.15.0: η πτήση στο βίντεο από την αποδέσμευση που μαρκαρίστηκε (αλλιώς η επίσημη), όπως στο Kinovea.
  var release = race.releaseMark !== null && race.releaseMark !== undefined ? race.releaseMark : start.blockTime;
  start.flightTime = release !== null && start.entryTime !== null && start.entryTime > release ? start.entryTime - release : null;
  start.t15 = timeAt[15] !== undefined ? timeAt[15] : null;
  // 2.15.0 (SWIM_STRICT_VALUES): κανένας δελφινισμός από την είσοδο έως την έξοδο = κενό (δεν μαρκαρίστηκαν εκεί, π.χ. μόνο σε
  // μια στροφή), όχι 0· όπως στο Kinovea.
  if (race.kicks.length) {
    var kFrom = start.entryTime !== null ? start.entryTime : 0;
    var kTo = start.breakout !== null ? start.breakout : firstWallT;
    var nKicks = race.kicks.filter(function (t) { return t > kFrom && t <= kTo; }).length;
    start.kicks = nKicks > 0 || !SWIM_STRICT_VALUES ? nKicks : null;
  }

  // ---- Στροφές
  var knownTimes = rows.filter(function (r) { return onVideo(r) !== null && r.isWall; }).map(onVideo);
  var turns = turnWalls.map(function (wall) {
    var tw = timeAt[wall] !== undefined ? timeAt[wall] : null;
    var res = { wall: wall, tWall: tw, pushoff: null, breakout: null, turnTime: null, underwaterTime: null, kicks: null, lastStrokeGap: null };
    // Στις σκυταλοδρομίες, στο τέλος κάθε διαδρομής η "στροφή" είναι η αλλαγή: ο επόμενος μπορεί να φύγει λίγο πριν την επαφή.
    res.exchange = race.relay && Math.abs((wall / (dist / 4)) - Math.round(wall / (dist / 4))) < 1e-9;
    // Ανάποδη στροφή: ελεύθερο ή ύπτιο, ίδιο στυλ πριν και μετά τον τοίχο. Οι υπόλοιπες (πεταλούδα, πρόσθιο, αλλαγή στυλ
    // στη μικτή) είναι ανοιχτές, με επαφή των χεριών στον τοίχο.
    res.styleIn = swimStyleAt_(race, wall);
    res.styleOut = swimStyleAt_(race, wall + pool);
    res.flip = !res.exchange && (res.styleIn === 'fs' || res.styleIn === 'bk') && res.styleOut === res.styleIn;
    // Χρόνοι -5/+15 (20 μονάδες) και τοίχος → +15 (όπως οι πίνακες επιπέδων "Τοίχος έως τα 15m κεφάλι").
    res.inOut = timeAt[wall - 5] !== undefined && timeAt[wall + 15] !== undefined ? timeAt[wall + 15] - timeAt[wall - 5] : null;
    res.out15 = tw !== null && timeAt[wall + 15] !== undefined ? timeAt[wall + 15] - tw : null;
    res.in5 = tw !== null && timeAt[wall - 5] !== undefined ? tw - timeAt[wall - 5] : null;
    if (tw === null) return res;
    // 2.15.0: τα γεγονότα του βίντεο (αποκόλληση, έξοδος, τελευταία χεριά, δελφινισμοί) από το καρέ του τοίχου (vw), όχι από
    // τον επίσημο χρόνο του (που ισχύει για τους χρόνους των σημείων), όπως στο Kinovea.
    var vw = videoAt[wall] !== undefined ? videoAt[wall] : tw;
    var nextT = swimFirst_(knownTimes, function (t) { return t > vw + 1e-9; });
    if (nextT === null) nextT = Infinity;
    var prevT = swimLast_(knownTimes, function (t) { return t < vw - 1e-9; });
    if (prevT === null) prevT = 0;

    var fromT = res.exchange ? vw - 0.5 : vw;
    res.pushoff = swimFirst_(race.feetOff, function (t) { return t > fromT && t < nextT; });
    res.breakout = swimFirst_(race.breakouts, function (t) { return t > vw && t < nextT; });
    var ls = swimLast_(race.strokes, function (t) { return t < vw && t > prevT; });
    if (ls !== null) res.lastStrokeGap = vw - ls;
    // (2.32.0, Kinovea 2.46.0) Ομαδικό: το επόμενο σκέλος ξεκινά στην αλλαγή όπως ο αγώνας στο σήμα (σήμα = η επαφή, vw)· η είσοδος του
    // κεφαλιού του (E) μετά τα πόδια από τον βατήρα και πριν από την έξοδό του (η πρώτη εκεί, όπως στην εκκίνηση), η πτήση από τα πόδια.
    if (res.exchange) {
      var entryFrom = res.pushoff !== null ? res.pushoff : fromT;
      var entryTo = res.breakout !== null ? res.breakout : nextT;
      var legEntry = swimFirst_(race.entries, function (t) { return t > entryFrom && t < entryTo; });
      res.touch = vw;
      res.entry = legEntry;
      res.entryTime = legEntry !== null ? legEntry - vw : null;
      res.flightTime = legEntry !== null && res.pushoff !== null && legEntry > res.pushoff ? legEntry - res.pushoff : null;
    }
    // Χρόνος στροφής: ανάποδη από την τελευταία είσοδο χεριού έως την αποκόλληση, ανοιχτή από την επαφή στον τοίχο
    // έως την αποκόλληση, αλλαγή σκυταλοδρομίας από την επαφή έως την αποδέσμευση του επόμενου.
    if (res.pushoff !== null) {
      if (!res.flip) res.turnTime = res.pushoff - vw;
      else if (ls !== null) res.turnTime = res.pushoff - ls;
    }
    // 2.15.0 (SWIM_STRICT_VALUES): ο υποβρύχιος χρόνος είναι B − F (αποκόλληση → έξοδος, όπως στο README και στην τεχνική
    // ανάλυση)· χωρίς αποκόλληση μένει κενός (πριν έπαιρνε σιωπηλά B − S, άλλον ορισμό, στον ίδιο πίνακα).
    if (res.breakout !== null && (res.pushoff !== null || !SWIM_STRICT_VALUES)) res.underwaterTime = res.breakout - (res.pushoff !== null ? res.pushoff : vw);
    if (race.kicks.length) {
      var to = res.breakout !== null ? res.breakout : nextT;
      res.kicks = race.kicks.filter(function (t) { return t > vw && t <= to; }).length;
    }
    return res;
  });
  // 2.15.0 (SWIM_STRICT_VALUES): 0 δελφινισμοί σε μια στροφή μόνο όταν μαρκαρίστηκαν σε άλλη στροφή (ο αναλυτής τους μετρούσε: μια
  // στροφή προσθίου χωρίς δελφινισμό)· σε καμία στροφή (μόνο στην εκκίνηση) δεν μετρήθηκαν: κενό, όχι 0. Όπως στο Kinovea.
  if (SWIM_STRICT_VALUES && !turns.some(function (t) { return t.kicks !== null && t.kicks > 0; }))
    turns.forEach(function (t) { t.kicks = null; });

  // ---- Τερματισμός
  var finish = { tFinish: timeAt[dist] !== undefined ? timeAt[dist] : null, lastStrokeGap: null };
  if (finish.tFinish !== null) {
    // 2.15.0: η τελευταία χεριά → επαφή στο βίντεο (το σημάδι του τερματισμού), όχι από τον επίσημο τελικό χρόνο.
    var vFinish = videoAt[dist] !== undefined ? videoAt[dist] : finish.tFinish;
    var prevWallT = swimLast_(knownTimes, function (t) { return t < vFinish - 1e-9; });
    var lastStroke = swimLast_(race.strokes, function (t) { return t < vFinish && (prevWallT === null || t > prevWallT); });
    if (lastStroke !== null) finish.lastStrokeGap = vFinish - lastStroke;
    finish.last5 = timeAt[dist - 5] !== undefined ? finish.tFinish - timeAt[dist - 5] : null;
    finish.last15 = timeAt[dist - 15] !== undefined ? finish.tFinish - timeAt[dist - 15] : null;
  }

  // ---- Ανά 50 (με τον ΔΑΚ)
  var blocks = swimBlocks50_(race, rows);

  // ---- Σύνοψη
  var totalStrokes = null;
  if (hasStrokes || race.segmentStrokes) {
    totalStrokes = 0;
    rows.forEach(function (r) { if (r.strokes) totalStrokes += r.strokes; });
    // 2.15.0 (SWIM_STRICT_VALUES): ένα τμήμα χωρίς χεριές (π.χ. σημείο χωρίς χρόνο) = σύνολο ελλιπές: κενό, όχι το μισό σύνολο.
    if (SWIM_STRICT_VALUES && !race.strokesPer50 && rows.some(function (r) { return r.strokes === null; })) totalStrokes = null;
  }
  // Μέση συχνότητα της καθαρής κολύμβησης, σταθμισμένη με τον χρόνο (κύκλοι / χρόνος· 2.11.0: οι κύκλοι από τη συχνότητα κάθε
  // τμήματος, όπως η στήλη I, και το μήκος κύκλου από τις χεριές).
  // 2.19.0: οι κύκλοι και οι χεριές κάθε τμήματος από τη συχνότητά του, ώστε το μήκος όλου να είναι η ταχύτητα της καθαρής
  // κολύμβησης ÷ τη συχνότητά της, όπως σε κάθε τμήμα.
  var cyc = 0, cycT = 0, cs = 0, cd = 0, cc = 0;
  rows.forEach(function (r) { if (r.sr !== null) { var c = r.sr * r.segTime / 60; cyc += c; cycT += r.segTime; cc += c; cs += c * r.ppc; cd += (P(r.d) - P(r.prevD)) * k; } });
  var daks = blocks.filter(function (b) { return b.dak !== null; }).map(function (b) { return b.dak; });
  var summary = {
    finalTime: finish.tFinish,
    avgVel: finish.tFinish ? dist * k / finish.tFinish : null,
    totalStrokes: totalStrokes,
    avgSr: cycT > 0 ? cyc * 60 / cycT : null,
    avgDps: cs > 0 ? cd / cs : null,
    avgSl: cc > 0 ? cd / cc : null,
    avgDak: daks.length ? daks.reduce(function (a, b) { return a + b; }, 0) / daks.length : null,
    marked: rows.filter(function (r) { return r.t !== null; }).length,
    total: rows.length
  };
  if (summary.avgSr === null && race.strokesPer50) {
    var wc = 0, wt = 0, ws = 0, wd = 0;
    blocks.forEach(function (b) {
      if (!b.whole) return;
      wc += b.strokes / swimPressesPerCycle_(b.style); wt += b.time; ws += b.strokes; wd += 50 * k;
    });
    if (wt > 0) { summary.avgSr = wc * 60 / wt; summary.avgDps = wd / ws; summary.avgSl = wd / wc; summary.whole50 = true; }
  }
  summary.startTime = start.t15;
  summary.turnsTime = null;
  var inOuts = turns.filter(function (t) { return t.inOut !== null; });
  // 2.15.0 (SWIM_STRICT_VALUES): οι στροφές μόνο όταν μετρήθηκαν όλες (αλλιώς η «Κολύμβηση» = τελικός − τα υπόλοιπα έβγαινε μεγαλύτερη).
  if (inOuts.length && (!SWIM_STRICT_VALUES || inOuts.length === turns.length)) summary.turnsTime = inOuts.reduce(function (s, t) { return s + t.inOut; }, 0);
  summary.finishTime = finish.last5 === undefined ? null : finish.last5;

  return { rows: rows, start: start, turns: turns, finish: finish, blocks: blocks, summary: summary, warnings: warnings, turnWalls: turnWalls };
}

/**
 * Τα 50άρια του αγώνα (σε μονάδες της πισίνας) με χρόνο, χεριές, Swolf, ΔΑΚ και τα σταθμισμένα της καθαρής κολύμβησης.
 * ΔΑΚ (Excel): (Χεριές + Χρόνος από τα 15 έως τον τοίχο) / 3,5, «για την αναγωγή ανά 10μ.». Γενικά, για κάθε μήκος του 50άρι
 * το παράθυρο είναι από τα 15 έως τον τοίχο και ο διαιρέτης είναι η απόστασή του σε μέτρα / 10: πισίνα 50μ. 3,5,
 * πισίνα 25μ. 1,0 ανά μήκος (2,0 για το 50άρι), 25yd 0,9144 ανά μήκος. Στις γιάρδες βγαίνει και «ανά 10yd».
 */
function swimBlocks50_(race, rows) {
  var pool = race.pool, k = race.k || 1, dist = race.distance;
  // (2.36.0) Οι αποστάσεις στην πισίνα (γιάρδες με mark15: το «15» στα 16.4 yd).
  var P = function (d) { return swimPos_(race, d); };
  var byD = {};
  rows.forEach(function (r) { byD[r.d] = r; });
  var inRange = function (r, a, b) { return r.prevD >= a - 1e-9 && r.d <= b + 1e-9; };
  var blocks = [];
  for (var b = 0; b + 50 <= dist + 1e-9; b += 50) {
    var e = b + 50;
    var re = byD[e];
    if (!re) continue;
    var rs = b === 0 ? null : byD[b];
    var blk = { from: b, to: e, cum: re.t, time: null, strokes: null, swolf: null, dak: null, dakYd: null, dakWindow: null,
      sr: null, dps: null, sl: null, vel: null, velYd: null, style: swimStyleAt_(race, e) };
    if (re.t !== null && (b === 0 || (rs && rs.t !== null))) blk.time = re.t - (b === 0 ? 0 : rs.t);
    var inBlock = rows.filter(function (r) { return inRange(r, b, e); });
    // 2.15.0 (SWIM_STRICT_VALUES): οι χεριές του 50 (και το Swolf) μόνο όταν όλα τα τμήματά του έχουν χεριές· ένα σημείο χωρίς χρόνο
    // έδινε το μισό 50 ως όλο (Swolf 62 → 43.5). Οι αναλύσεις της βιβλιοθήκης με χεριές ανά 50 όπως πριν (όλο το 50 σε ένα τμήμα).
    var complete = function (list) { return SWIM_STRICT_VALUES && !race.strokesPer50 ? list.every(function (r) { return r.strokes !== null; }) : list.some(function (r) { return r.strokes !== null; }); };
    if (inBlock.length && complete(inBlock))
      blk.strokes = inBlock.reduce(function (s, r) { return s + (r.strokes || 0); }, 0);
    if (blk.time !== null && blk.strokes !== null) blk.swolf = blk.time + blk.strokes;
    if (blk.time !== null && blk.time > 0) {
      blk.vel = 50 * k / blk.time;
      if (race.poolUnit === 'yd') blk.velYd = 50 / blk.time;
    }

    var sumS = 0, sumT = 0, sumW = 0, ok = true, any = false;
    for (var w = b; w < e - 1e-9; w += pool) {
      var a15 = byD[w + 15], aw = byD[Math.min(w + pool, e)];
      if (!a15 || !aw || a15.t === null || aw.t === null || aw.d <= a15.d) { ok = false; break; }
      var win = rows.filter(function (r) { return inRange(r, a15.d, aw.d); });
      if (!win.length || !complete(win)) { ok = false; break; }
      win.forEach(function (r) { if (r.strokes !== null) { any = true; sumS += r.strokes; } });
      sumT += aw.t - a15.t;
      sumW += P(aw.d) - P(a15.d);
    }
    if (ok && any && sumW > 0) {
      blk.dak = (sumS + sumT) / (sumW * k / 10);
      blk.dakWindow = sumW * k / 10;
      if (race.poolUnit === 'yd') blk.dakYd = (sumS + sumT) / (sumW / 10);
    }

    var cyc = 0, ct = 0, cs = 0, cd = 0, cc = 0;
    rows.forEach(function (r) {
      if (r.sr === null || !inRange(r, b, e)) return;
      // 2.19.0: οι κύκλοι και οι χεριές από τη συχνότητα του τμήματος (όπως στο σύνολο).
      var c = r.sr * r.segTime / 60;
      cyc += c; ct += r.segTime; cc += c; cs += c * r.ppc; cd += (P(r.d) - P(r.prevD)) * k;
    });
    blk.sr = ct > 0 ? cyc * 60 / ct : null;
    blk.dps = cs > 0 ? cd / cs : null;
    blk.sl = cc > 0 ? cd / cc : null;
    // Χεριές ανά 50 (παλιό Excel 400-1500μ.): συχνότητα και μήκος χεριάς σε όλο το 50, όπως τα υπολόγιζε το Excel.
    if (race.strokesPer50 && blk.sr === null && blk.strokes && blk.time > 0) {
      var ppc50 = swimPressesPerCycle_(blk.style);
      blk.sr = (blk.strokes / ppc50) * 60 / blk.time;
      blk.dps = 50 * k / blk.strokes;
      blk.sl = 50 * k / (blk.strokes / ppc50);
      blk.whole = true;
    }
    blocks.push(blk);
  }
  return blocks;
}

// ---------------------------------------------------------------------------------------------
// Layout (pure) – περιγραφή του φύλλου: τιμές, τύποι, μορφοποίηση, γραφήματα
// ---------------------------------------------------------------------------------------------

function swimColLetter_(c) {
  var s = '';
  while (c > 0) {
    var m = (c - 1) % 26;
    s = String.fromCharCode(65 + m) + s;
    c = Math.floor((c - 1) / 26);
  }
  return s;
}

function swimA1_(r, c) { return swimColLetter_(c) + r; }

function SwimGrid_() {
  this.cells = {};
  this.maxRow = 0;
  this.maxCol = 0;
  this.merges = [];
  this.boxes = [];
  // Ύψη γραμμών του σχεδίου (px στις γραμματοσειρές του layout· στο φύλλο × SWIM_FONT_SCALE και όσο χρειάζεται
  // το κείμενο) και ακριβή ύψη (κενές γραμμές των σελίδων, σχόλια): βλ. swimRowHeight_.
  this.rowHeights = {};
  this.exactHeights = {};
  this.byRow = {};
  this.mergeAt = {};
  this.covered = {};
  this.need = {};
}

SwimGrid_.prototype.set = function (r, c, v, fmt) {
  var key = r + ':' + c;
  var cell = this.cells[key] || { r: r, c: c };
  if (v !== undefined) cell.v = v;
  if (fmt) {
    for (var k in fmt) if (Object.prototype.hasOwnProperty.call(fmt, k)) cell[k] = fmt[k];
  }
  this.cells[key] = cell;
  (this.byRow[r] = this.byRow[r] || {})[c] = cell;
  delete this.need[r];
  if (r > this.maxRow) this.maxRow = r;
  if (c > this.maxCol) this.maxCol = c;
  return cell;
};

SwimGrid_.prototype.get = function (r, c) {
  return this.cells[r + ':' + c];
};

SwimGrid_.prototype.merge = function (r, c, r2, c2) {
  this.merges.push([r, c, r2, c2]);
  this.mergeAt[r + ':' + c] = [r, c, r2, c2];
  for (var rr = r; rr <= r2; rr++) {
    for (var cc = c; cc <= c2; cc++) if (rr !== r || cc !== c) this.covered[rr + ':' + cc] = true;
    delete this.need[rr];
  }
};

SwimGrid_.prototype.box = function (r, c, r2, c2) {
  this.boxes.push([r, c, r2, c2]);
};

SwimGrid_.prototype.section = function (r, text, lastCol) {
  this.set(r, 1, text, { bg: SWIM_COLORS.section, color: SWIM_COLORS.sectionText, bold: true, size: 11 });
  for (var c = 2; c <= lastCol; c++) this.set(r, c, '', { bg: SWIM_COLORS.section });
  this.merge(r, 1, r, lastCol);
  this.rowHeights[r] = 26;
};

SwimGrid_.prototype.headers = function (r, labels, c0) {
  var self = this, first = c0 || 1;
  labels.forEach(function (label, i) {
    self.set(r, first + i, label, { bg: SWIM_COLORS.header, color: SWIM_COLORS.headerText, bold: true, wrap: true, align: 'center', valign: 'middle', size: 8 });
  });
  this.rowHeights[r] = 44;
};

var SWIM_FMT = {
  time: '0.00',
  vel: '0.00',
  strokes: '0.0',
  sr: '0.0',
  dps: '0.00',
  pct: '0.0%',
  int: '0'
};

function swimF_(fmt, kind) {
  var base = {};
  if (fmt) base.fmt = fmt;
  if (kind === 'formula') base.bg = SWIM_COLORS.formula;
  else if (kind === 'auto') base.bg = SWIM_COLORS.auto;
  else if (kind === 'input') base.bg = SWIM_COLORS.input;
  else if (kind === 'label') { base.bg = SWIM_COLORS.label; base.bold = true; base.color = SWIM_COLORS.title; base.wrap = true; }
  base.align = 'center';
  return base;
}

/** Σύντομο hash (FNV-1a, 32 bit) για τις υπογραφές του layout. */
function swimHash_(s) {
  var h = 0x811c9dc5;
  var str = String(s);
  for (var i = 0; i < str.length; i++) {
    h ^= str.charCodeAt(i);
    h = (h + ((h << 1) + (h << 4) + (h << 7) + (h << 8) + (h << 24))) >>> 0;
  }
  return ('0000000' + h.toString(16)).slice(-8);
}

/**
 * Υπογραφή της δομής του φύλλου: όταν αλλάζει, το φύλλο ξαναφτιάχνεται. Περιέχει τα σημεία ελέγχου, την πισίνα,
 * τις συγκρίσεις (οι τιμές τους γράφονται στατικά) και τη δομή της τεχνικής ανάλυσης (οι τιμές της όχι: γράφονται
 * σε κάθε ενημέρωση, όπως οι χρόνοι).
 */
function swimLayoutSignature_(race, extras, pageHeight, panelsFirst) {
  var x = extras || {};
  var sig = function (o) { return o ? String(o.id || '') + ':' + swimHash_(JSON.stringify(o.race)) : ''; };
  var s = {
    // 10 (2.9.5): ο ΔΑΚ κάθε 50άρι στη στήλη L των χρόνων· 11 (2.11.0): μία στήλη συχνότητας· 12 (2.19.0): DPS και SL από την
    // ταχύτητα και τη συχνότητα· 13 (2.20.0): οι ταχύτητες των φάσεων της εκκίνησης και η έξοδος → +15 των στροφών· 14 (2.21.0):
    // η εκκίνηση και οι στροφές με τη σειρά των γεγονότων, χωρίς ισχία και πόδια. Τα report ξαναφτιάχνονται μία φορά.
    v: SWIM_DAK50 ? 14 : 9,
    kind: race.kind,
    d: race.checkpoints.map(function (c) { return c.d; }),
    pool: race.pool,
    unit: race.poolUnit,
    dist: race.distance,
    style: race.style,
    relay: race.relay,
    pb: sig(x.pb),
    elite: sig(x.elite),
    finalists: (x.finalists || []).length ? swimHash_(JSON.stringify([x.finalsLabel || ''].concat(x.finalists.map(function (f) {
      return [f.label, f.race.checkpoints, f.race.segmentStrokes || null];
    })))) : '',
    finalsMetrics: race.finals && race.finals.metrics && race.finals.metrics.length ? race.finals.metrics.length + ':' + race.finals.label : '',
    bench: x.benchmarks ? swimHash_(JSON.stringify(x.benchmarks)) : '',
    tech: swimTechSignature_(race, x),
    final: race.finalFrame ? race.finalFrame.fileId : '',
    graphics: race.graphics ? [race.graphics.summary || '', race.graphics.versus || ''].join(',') +
      (race.graphics['panel-start'] || race.graphics['panel-turn'] ? ',' + [race.graphics['panel-start'] || '', race.graphics['panel-turn'] || ''].join(',') : '') : '',
    page: pageHeight || 0
  };
  // Η γλώσσα (2.7.7): ένα report στην άλλη γλώσσα ξαναφτιάχνεται· τα ελληνικά χωρίς κλειδί, όπως πριν.
  if (SWIM_LANG_ === 'en') s.lang = 'en';
  // (2.18.2) Ο πίνακας του Kinovea πριν από τα νούμερα: το report ξαναφτιάχνεται (τα άλλα χωρίς κλειδί, όπως πριν).
  if (panelsFirst) s.panelsFirst = 1;
  return JSON.stringify(s);
}

// ---------------------------------------------------------------------------------------------
// Σελίδες του PDF: πίνακες, γραφήματα και εικόνες δεν κόβονται ανάμεσα σε δύο σελίδες
//
// Το PDF του Google Sheets αλλάζει σελίδα ανάμεσα σε γραμμές (μια γραμμή δεν κόβεται ποτέ), ενώ τα γραφήματα και
// οι εικόνες πάνω από τα κελιά κόβονται όπου πέσει η αλλαγή σελίδας. Το layout φτιάχνεται δύο φορές: η πρώτη μετρά
// το ύψος κάθε ενότητας (swimKeep_ … swimKeepEnd_), η δεύτερη βάζει πριν από όποια ενότητα δεν χωρά στο υπόλοιπο της
// σελίδας λεπτές κενές γραμμές ως το τέλος της, ώστε η ενότητα να αρχίζει στην επόμενη. Όλες οι γραμμές του φύλλου
// έχουν σταθερό ύψος (swimRenderLayout_), οπότε οι σελίδες πέφτουν εκεί που υπολογίστηκαν.
// ---------------------------------------------------------------------------------------------

/**
 * Ευανάγνωστο PDF: οι γραμματοσειρές του layout × 1.2 στο φύλλο και στενότερες στήλες (A 110, N 52, οι άλλες 74,
 * σύνολο A-O 1124 px), ώστε στη σελίδα A4 τα νούμερα να βγαίνουν ~8 pt (πριν ~5 pt).
 */
var SWIM_FONT_SCALE = 1.2;
/** Ύψος γραμμής χωρίς άλλη ρύθμιση (px): κείμενο 12 pt. */
var SWIM_ROW_H = 25;
/** Ύψος γραμμής κειμένου ως προς το μέγεθος της γραμματοσειράς (Roboto, με λίγο περιθώριο). */
var SWIM_LINE = 1.17;

/** Μέγεθος γραμματοσειράς στο φύλλο (pt) για μέγεθος του layout (10 αν δεν ορίζεται). */
function swimFontSize_(size) {
  return Math.round((size || 10) * SWIM_FONT_SCALE);
}

/** Πλάτη χαρακτήρων της Roboto (em): a-z, A-Z, α-ω, Α-Ω (U+03A2 δεν υπάρχει). */
var SWIM_EM = {
  latinLower: [.53, .55, .51, .55, .52, .34, .55, .54, .24, .24, .5, .24, .86, .54, .56, .55, .55, .33, .5, .32, .54, .47, .74, .49, .46, .49],
  latinUpper: [.65, .62, .65, .66, .57, .55, .68, .71, .27, .55, .63, .54, .87, .71, .69, .63, .69, .62, .59, .6, .65, .64, .89, .63, .6, .6],
  greekLower: [.56, .56, .48, .55, .5, .46, .55, .55, .27, .52, .5, .57, .48, .46, .56, .6, .56, .48, .57, .5, .54, .7, .5, .72, .8],
  greekUpper: [.65, .62, .54, .69, .57, .6, .71, .69, .27, .63, .65, .87, .71, .57, .69, .71, .63, .6, .58, .6, .6, .76, .63, .76, .66],
  // τονισμένα → το βασικό γράμμα (+ λίγο για τον τόνο στα κεφαλαία)
  accented: { 0x3AC: 0x3B1, 0x3AD: 0x3B5, 0x3AE: 0x3B7, 0x3AF: 0x3B9, 0x3CC: 0x3BF, 0x3CD: 0x3C5, 0x3CE: 0x3C9, 0x3CA: 0x3B9, 0x3CB: 0x3C5,
    0x390: 0x3B9, 0x3B0: 0x3C5, 0x386: 0x391, 0x388: 0x395, 0x389: 0x397, 0x38A: 0x399, 0x38C: 0x39F, 0x38E: 0x3A5, 0x38F: 0x3A9 },
  other: { 32: .25, 46: .26, 44: .22, 58: .24, 59: .22, 40: .35, 41: .35, 91: .27, 93: .27, 45: .29, 47: .41, 37: .74, 43: .57,
    61: .55, 39: .17, 34: .32, 33: .26, 63: .47, 38: .63, 42: .43, 95: .45, 60: .51, 62: .52, 183: .26, 0x387: .26, 176: .38,
    177: .54, 0x2013: .55, 0x2014: .9, 0x2192: .9, 0x2190: .9 }
};

/** Πλάτος χαρακτήρα της Roboto σε em (κατά προσέγγιση). */
function swimCharEm_(code) {
  var extra = 0;
  if (SWIM_EM.accented[code]) { extra = code < 0x390 ? 0.08 : 0; code = SWIM_EM.accented[code]; }
  if (code >= 48 && code <= 57) return 0.56;
  if (code >= 97 && code <= 122) return SWIM_EM.latinLower[code - 97];
  if (code >= 65 && code <= 90) return SWIM_EM.latinUpper[code - 65];
  if (code >= 0x3B1 && code <= 0x3C9) return SWIM_EM.greekLower[code - 0x3B1];
  if (code >= 0x391 && code <= 0x3A9) return (SWIM_EM.greekUpper[code - 0x391 - (code > 0x3A1 ? 1 : 0)] || 0.65) + extra;
  var o = SWIM_EM.other[code];
  return o !== undefined ? o : 0.62;
}

/**
 * Γραμμές που πιάνει ένα κείμενο σε πλάτος width px (αναδίπλωση στις λέξεις, όπως στο Sheets). Ρυθμισμένο πάνω σε
 * PDF του Google Sheets: κεφαλίδες 8 pt bold σε στήλες 84 px έπιασαν 3 και 4 γραμμές.
 */
function swimTextLines_(text, width, px, bold) {
  var k = px * 1.02 * (bold ? 1.04 : 1);
  var measure = function (s) {
    var w = 0;
    for (var i = 0; i < s.length; i++) w += swimCharEm_(s.charCodeAt(i));
    return w * k;
  };
  var space = measure(' '), lines = 0;
  String(text).split('\n').forEach(function (para) {
    var count = 1, line = 0;
    para.split(' ').forEach(function (word) {
      if (!word) { line += space; return; }
      var ww = measure(word);
      if (line > 0 && line + space + ww <= width) { line += space + ww; return; }
      if (line > 0) { count++; line = 0; }
      while (ww > width) { count++; ww -= width; }
      line = ww;
    });
    lines += count;
  });
  return Math.max(1, lines);
}

/** Ύψος (px) για κείμενο σε πλάτος width px, με μέγεθος γραμματοσειράς του layout size. */
function swimTextHeight_(text, width, size, bold) {
  var px = swimFontSize_(size) * 4 / 3;
  return Math.ceil(swimTextLines_(text, width - 5, px, bold) * px * SWIM_LINE + 6);
}

/** Πόσο ύψος θέλει το περιεχόμενο μιας γραμμής: κείμενο (με αναδίπλωση στο πλάτος του κελιού), τύποι και αριθμοί. */
function swimRowNeed_(g, r) {
  var row = g.byRow[r], need = 0;
  if (!row) return 0;
  Object.keys(row).forEach(function (k) {
    var cell = row[k], c = Number(k);
    if (g.covered[r + ':' + c]) return;
    var m = g.mergeAt[r + ':' + c];
    if (m && m[2] > m[0]) return;
    var v = cell.v;
    var formula = typeof v === 'string' && v.charAt(0) === '=';
    var text = formula || v === null || v === undefined || v === '' ? '' : String(v);
    // Κενό κελί χωρίς δική του γραμματοσειρά (τιμές που γράφονται αργότερα): αρκεί το κανονικό ύψος.
    if (!text && !formula && !cell.size && !cell.bold) return;
    var width = 0;
    for (var cc = c; cc <= (m ? m[3] : c); cc++) width += swimColumnWidth_(cc);
    var px = swimFontSize_(cell.size) * 4 / 3;
    var lines = !text ? 1 : (cell.wrap ? swimTextLines_(text, width - 5, px, cell.bold) : text.split('\n').length);
    need = Math.max(need, Math.ceil(lines * px * SWIM_LINE + 6));
  });
  return need;
}

/**
 * Το ύψος μιας γραμμής στο φύλλο (px): ακριβές όπου ορίζεται (κενές γραμμές σελίδας, σχόλια), αλλιώς το ύψος του
 * σχεδίου × SWIM_FONT_SCALE ή όσο χρειάζεται το περιεχόμενο. Το ίδιο ύψος μπαίνει στο φύλλο (σταθερό) και
 * υπολογίζει τις σελίδες του PDF.
 */
function swimRowHeight_(g, r) {
  if (g.exactHeights[r] > 0) return g.exactHeights[r];
  var base = g.rowHeights[r] > 0 ? Math.max(2, Math.round(g.rowHeights[r] * SWIM_FONT_SCALE)) : SWIM_ROW_H;
  if (g.need[r] === undefined) g.need[r] = swimRowNeed_(g, r);
  return Math.max(base, g.need[r]);
}

/** Πλάτος στήλης του report (px): A 110, N 52 (στυλ), οι άλλες 74. */
function swimColumnWidth_(c) {
  return c === 1 ? 110 : (c === 14 ? 52 : 74);
}

/** Συνολικό πλάτος των στηλών 1..nc (px): το πλάτος που χωράει στη σελίδα του PDF. */
function swimLayoutWidth_(nc) {
  var w = 0;
  for (var c = 1; c <= nc; c++) w += swimColumnWidth_(c);
  return w;
}

/** Στήλη και απόσταση μέσα σε αυτήν (px) για μια θέση x από την αριστερή άκρη του φύλλου. */
function swimColumnAt_(x) {
  var c = 1, left = 0;
  while (left + swimColumnWidth_(c) <= x) { left += swimColumnWidth_(c); c++; }
  return { col: c, offset: Math.max(0, Math.round(x - left)) };
}

function swimNewPaging_(height, plan) {
  return { H: height, plan: plan, count: {}, open: {}, blocks: {}, fillers: 0 };
}

/** Θέση (px από την κορυφή της σελίδας του PDF) όπου αρχίζει η γραμμή row. */
function swimPageTop_(g, row, H) {
  var y = 0;
  for (var r = 1; r < row; r++) {
    var h = swimRowHeight_(g, r);
    y = y > 0 && y + h > H ? h : y + h;
  }
  return y;
}

/**
 * Αρχή ενότητας που δεν κόβεται: γραφήματα, εικόνες και στιγμιότυπα (whole) ολόκληρα σε μία σελίδα· πίνακες ολόκληροι
 * αν πιάνουν ως 40% της σελίδας, αλλιώς τουλάχιστον ο τίτλος με τις πρώτες γραμμές τους (οι υπόλοιπες συνεχίζουν
 * στην επόμενη σελίδα). Επιστρέφει τη γραμμή όπου αρχίζει τελικά η ενότητα.
 */
var SWIM_KEEP_TABLE = 0.4;

function swimKeep_(L, row, name, whole) {
  var P = L.paging;
  if (!P) return row;
  var n = P.count[name] = (P.count[name] || 0) + 1;
  var id = name + '#' + n;
  P.open[name] = id;
  var b = P.plan ? P.plan[id] : null;
  if (b && P.H > 0) {
    var y = swimPageTop_(L.g, row, P.H);
    var need = b.h <= P.H * (whole ? 1 : SWIM_KEEP_TABLE) ? b.h : b.head;
    var rest = P.H - y;
    // Αν δεν χωρά ούτε η πρώτη γραμμή, η σελίδα αλλάζει μόνη της.
    if (y > 0 && need > rest && rest >= b.h1) row = swimFillPage_(L, row, rest);
  }
  P.blocks[id] = { first: row, last: row, headLast: row };
  return row;
}

/** Τέλος της ενότητας name: τελευταία γραμμή της και ως πού μένει ενωμένη αν δεν χωρά σε μία σελίδα. */
function swimKeepEnd_(L, name, last, headLast) {
  var P = L.paging;
  var b = P ? P.blocks[P.open[name]] : null;
  if (!b) return;
  b.last = Math.max(b.first, last);
  b.headLast = Math.min(b.last, headLast !== undefined ? headLast : b.first + 3);
}

/**
 * Κενές γραμμές (έως 20 px η καθεμία) που γεμίζουν το υπόλοιπο της σελίδας εκτός από 2 px: η επόμενη γραμμή
 * (τουλάχιστον 21 px) δεν χωρά και αρχίζει στην επόμενη σελίδα.
 */
function swimFillPage_(L, row, rest) {
  var total = Math.floor(rest) - 2;
  if (total < 1) return row;
  var n = Math.ceil(total / 20);
  var base = Math.floor(total / n), extra = total - base * n;
  for (var i = 0; i < n; i++) L.g.exactHeights[row + i] = base + (i < extra ? 1 : 0);
  L.paging.fillers += n;
  return row + n;
}

/**
 * (2.18.0) Η γραμμή row στην αρχή της επόμενης σελίδας του PDF (κενές γραμμές ως το τέλος αυτής), εκτός αν είναι ήδη στην αρχή μιας
 * σελίδας. Στο πρώτο πέρασμα (χωρίς ύψος σελίδας) τίποτα.
 */
function swimNewPage_(L, row) {
  var P = L.paging;
  if (!P || !(P.H > 0)) return row;
  var y = swimPageTop_(L.g, row, P.H);
  return y > 0 ? swimFillPage_(L, row, P.H - y) : row;
}

/** Ύψος κάθε ενότητας του πρώτου περάσματος: { id: { h, head, h1 } }. */
function swimPagePlan_(layout) {
  var g = layout.grid, blocks = layout.paging.blocks, plan = {};
  Object.keys(blocks).forEach(function (id) {
    var b = blocks[id], h = 0, head = 0;
    for (var r = b.first; r <= b.last; r++) {
      var rh = swimRowHeight_(g, r);
      h += rh;
      if (r <= b.headLast) head += rh;
    }
    plan[id] = { h: h, head: head, h1: swimRowHeight_(g, b.first) };
  });
  return plan;
}

/** Οι γραμμές και οι στήλες που τυπώνονται: ως το κάτω άκρο του τελευταίου πίνακα, γραφήματος ή εικόνας. */
function swimPrintArea_(layout) {
  var g = layout.grid, last = g.maxRow;
  var bottom = function (row, height) {
    var y = 0, r = row;
    while (y < height) { y += swimRowHeight_(g, r); r++; }
    return r - 1;
  };
  layout.charts.forEach(function (c) { last = Math.max(last, bottom(c.row, (c.offsetY || 0) + c.height)); });
  (layout.images || []).forEach(function (im) { last = Math.max(last, bottom(im.row, (im.offsetY === undefined ? 4 : im.offsetY) + im.height)); });
  layout.print = { rows: last, cols: Math.max(g.maxCol, layout.lastCol) };
  if (layout.lastRow < last) layout.lastRow = last;
}

function swimCleanFormulas_(rowsSel, T0, K) {
  var cyc = [], str = [], dst = [], rate = [], rateT = [];
  var mult = K || '';
  rowsSel.forEach(function (x) {
    var r = T0 + x.i;
    // 2.11.0: η συχνότητα από τη στήλη I (μία συχνότητα: από τους χρόνους ή από τις χεριές), σταθμισμένη με τον χρόνο.
    var okI = 'AND(ISNUMBER(I' + r + '),ISNUMBER(K' + r + '))';
    // 2.19.0: οι κύκλοι και οι χεριές του τμήματος από τη συχνότητά του (I × χρόνος ÷ 60), όπως το swimAnalyze_.
    cyc.push('IF(' + okI + ',I' + r + '*K' + r + '/60,0)');
    str.push('IF(' + okI + ',I' + r + '*K' + r + '/60' + (x.row.ppc === 1 ? '' : '*' + x.row.ppc) + ',0)');
    // (2.36.0) Η απόσταση του τμήματος στην πισίνα (γιάρδες με mark15: από τα 16.4 yd, x.len).
    dst.push('IF(' + okI + ',' + (x.len !== undefined ? x.len : x.row.d - x.row.prevD) + mult + ',0)');
    rate.push('IF(' + okI + ',I' + r + '*K' + r + ',0)');
    rateT.push('IF(' + okI + ',K' + r + ',0)');
  });
  if (!rowsSel.length) return { sr: '', dps: '', sl: '' };
  var C = '(' + cyc.join('+') + ')', S = '(' + str.join('+') + ')', D = '(' + dst.join('+') + ')';
  var R = '(' + rate.join('+') + ')', RT = '(' + rateT.join('+') + ')';
  return {
    sr: '=IFERROR(IF(' + RT + '=0,"",' + R + '/' + RT + '),"")',
    dps: '=IFERROR(IF(' + S + '=0,"",' + D + '/' + S + '),"")',
    sl: '=IFERROR(IF(' + C + '=0,"",' + D + '/' + C + '),"")'
  };
}

/**
 * Συχνότητα / DPS / SL σε όλο το 50 (γραμμή x του πίνακα ανά 50: B χρόνος, D χεριές), για αναλύσεις με χεριές ανά 50
 * (παλιό Excel 400-1500μ.), όπως τα υπολόγιζε το Excel.
 */
function swimWhole50Formulas_(x, style, K) {
  var ppc = swimPressesPerCycle_(style);
  var cyc = ppc === 1 ? 'D' + x : 'D' + x + '/' + ppc;
  var ok = 'OR(D' + x + '="",D' + x + '=0,B' + x + '="",B' + x + '=0)';
  return {
    sr: '=IFERROR(IF(' + ok + ',"",' + cyc + '*60/B' + x + '),"")',
    dps: '=IFERROR(IF(' + ok + ',"",50' + (K || '') + '/D' + x + '),"")',
    sl: '=IFERROR(IF(' + ok + ',"",50' + (K || '') + '/(' + cyc + ')),"")'
  };
}

/** Συχνότητα και DPS όλου του αγώνα από τα 50άρια (χεριές ανά 50), με τα πατήματα ανά κύκλο του στυλ κάθε 50. */
function swimWhole50Totals_(L) {
  var race = L.race, K = L.K || '';
  var cyc = [], tim = [], str = [], dst = [];
  Object.keys(L.per50Rows || {}).forEach(function (dEnd) {
    var x = L.per50Rows[dEnd];
    var ppc = swimPressesPerCycle_(swimStyleAt_(race, Number(dEnd)));
    var ok = 'AND(ISNUMBER(D' + x + '),D' + x + '>0,ISNUMBER(B' + x + '))';
    cyc.push('IF(' + ok + ',D' + x + '/' + ppc + ',0)');
    tim.push('IF(' + ok + ',B' + x + ',0)');
    str.push('IF(' + ok + ',D' + x + ',0)');
    dst.push('IF(' + ok + ',50' + K + ',0)');
  });
  if (!cyc.length) return { sr: '', dps: '' };
  var C = '(' + cyc.join('+') + ')', T = '(' + tim.join('+') + ')', S = '(' + str.join('+') + ')', D = '(' + dst.join('+') + ')';
  return { sr: '=IFERROR(IF(' + T + '=0,"",' + C + '*60/' + T + '),"")', dps: '=IFERROR(IF(' + S + '=0,"",' + D + '/' + S + '),"")' };
}

/**
 * ΔΑΚ ενός 50άρι ως τύπος του φύλλου: (χεριές + χρόνος από τα 15 έως τον τοίχο) / (απόσταση σε μέτρα / 10),
 * για κάθε μήκος του 50άρι (στα 50μ. /3,5 όπως στο Excel, στα 25μ. /1,0 ανά μήκος). perYard: "ανά 10yd".
 */
/**
 * (2.15.0) Η συνθήκη του φύλλου «λείπουν χεριές σε αυτά τα κελιά»: με SWIM_STRICT_VALUES κάθε κενό (ένα τμήμα χωρίς χρόνο), αλλιώς
 * μόνο όταν λείπουν όλες (όπως πριν· και οι αναλύσεις της βιβλιοθήκης με χεριές ανά 50, όπου μόνο το τελευταίο τμήμα έχει χεριές).
 */
function swimStrokesMissing_(race, range) {
  return SWIM_STRICT_VALUES && !race.strokesPer50 ? 'COUNT(' + range + ')<ROWS(' + range + ')' : 'COUNT(' + range + ')=0';
}

function swimDakFormula_(race, rowOf, b, perYard) {
  var pool = race.pool, e = b + 50;
  var times = [], sums = [], counts = [], blanks = [], missing = [], width = 0;
  for (var w = b; w < e - 1e-9; w += pool) {
    var r15 = rowOf[w + 15], rw = rowOf[Math.min(w + pool, e)];
    if (r15 === undefined || rw === undefined || rw <= r15) return '';
    times.push('(B' + rw + '-B' + r15 + ')');
    sums.push('SUM(H' + (r15 + 1) + ':H' + rw + ')');
    counts.push('COUNT(H' + (r15 + 1) + ':H' + rw + ')');
    missing.push(swimStrokesMissing_(race, 'H' + (r15 + 1) + ':H' + rw));
    blanks.push('B' + rw + '=""', 'B' + r15 + '=""');
    // (2.36.0) Γιάρδες με mark15: από τα 16.4 yd (swimPos_) ως τον τοίχο.
    width += swimPos_(race, Math.min(w + pool, e)) - swimPos_(race, w + 15);
  }
  if (!times.length || width <= 0) return '';
  var div = perYard ? width / 10 : width * race.k / 10;
  var divText = String(Math.round(div * 1e6) / 1e6);
  if (SWIM_STRICT_VALUES && !race.strokesPer50)
    return '=IF(OR(' + blanks.join(',') + ',' + missing.join(',') + '),"",(' + times.join('+') + '+' + sums.join('+') + ')/' + divText + ')';
  if (times.length === 1)
    return '=IF(OR(' + blanks[1] + ',' + blanks[0] + ',' + counts[0] + '=0),"",(' + times[0] + '+' + sums[0] + ')/' + divText + ')';
  return '=IF(OR(' + blanks.join(',') + ',' + counts.join('+') + '=0),"",(' + times.join('+') + '+' + sums.join('+') + ')/' + divText + ')';
}

/**
 * Το layout του report σε δύο περάσματα: το πρώτο μετρά τις ενότητες, το δεύτερο τις βάζει στις σελίδες του PDF
 * (extras.pageHeight(πλάτος) δίνει το ύψος της σελίδας σε px του φύλλου· χωρίς αυτό, ο υπολογισμός από το A4).
 */
function swimBuildLayout_(race, analysis, extras) {
  extras = extras || {};
  var build = function (paging) {
    return race.kind === 'training' ? swimBuildTechLayout_(race, analysis, extras, paging) : swimBuildRaceLayout_(race, analysis, extras, paging);
  };
  var layout = build(swimNewPaging_(0, null));
  var width = swimLayoutWidth_(Math.max(layout.grid.maxCol, layout.lastCol));
  var height = 0;
  try {
    height = typeof extras.pageHeight === 'function' ? extras.pageHeight(width) : swimPdfEstimatedHeight_(width);
  } catch (e) {
    height = swimPdfEstimatedHeight_(width);
  }
  var panelsFirst = false;
  if (height > 0) {
    var paging = swimNewPaging_(height, swimPagePlan_(layout));
    // (2.18.2) Ο πίνακας του Kinovea στην πρώτη σελίδα της αναφοράς της τεχνικής: πριν από τα νούμερα όταν μετά από αυτά δεν χωρά εκεί.
    panelsFirst = race.kind === 'training' && swimPanelPastFirstPage_(race, layout, height);
    if (panelsFirst) paging.panelsFirst = true;
    layout = build(paging);
  }
  layout.page = { width: width, height: height > 0 ? height : 0, fillers: layout.paging.fillers };
  if (panelsFirst) layout.page.panelsFirst = true;
  layout.signature = swimLayoutSignature_(race, extras, layout.page.height, panelsFirst);
  swimPrintArea_(layout);
  return layout;
}

/**
 * (2.18.2) Ο (πρώτος) πίνακας του Kinovea μιας αναφοράς τεχνικής, όπως τον έβαλε το πρώτο πέρασμα (μετά τα νούμερα, χωρίς αλλαγές
 * σελίδας), τελειώνει μετά την πρώτη σελίδα του PDF (ύψος H): τότε μπαίνει πριν από τα νούμερα.
 */
function swimPanelPastFirstPage_(race, layout, H) {
  var gr = race.graphics || {};
  var ids = [gr['panel-start'], gr['panel-turn']].filter(function (x) { return x; });
  if (!ids.length || !(H > 0)) return false;
  var im = (layout.images || []).filter(function (x) { return ids.indexOf(x.fileId) >= 0; })
    .sort(function (a, b) { return a.row - b.row; })[0];
  if (!im) return false;
  var y = 0;
  for (var r = 1; r < im.row; r++) y += swimRowHeight_(layout.grid, r);
  return y + (im.offsetY === undefined ? 4 : im.offsetY) + im.height > H;
}

function swimBuildRaceLayout_(race, analysis, extras, paging) {
  var yards = race.poolUnit === 'yd';
  var L = {
    g: new SwimGrid_(), race: race, analysis: analysis, extras: extras, rows: analysis.rows, n: analysis.rows.length,
    U: swimUnitLabel_(race), K: race.k === 1 ? '' : '*' + race.k, yards: yards, LAST: 15, WIDE: yards ? 16 : 15, paging: paging
  };
  var layout = { signature: '', grid: L.g, charts: [], images: [], inputs: { blocks: [] }, kpi: {}, paging: paging };
  L.layout = layout;

  // Θέσεις που χρειάζονται οι τύποι από την αρχή (KPI): εκκίνηση στη γραμμή 12, χρόνοι από τη 17 (2.35.1: χωρίς την κάρτα
  // σύνοψης του βίντεο πριν από αυτές).
  L.startRow = 12;
  // 2.21.0: η εκκίνηση πάλι σε μία γραμμή (οι ταχύτητες των φάσεων μέσα της, με τη σειρά τους· 2.20.0: δύο γραμμές ακόμη).
  L.T0 = L.startRow + 6;
  L.rowOf = {};
  L.rows.forEach(function (row, i) { L.rowOf[row.d] = L.T0 + i; });
  L.lastRow = L.T0 + L.n - 1;
  L.rN = L.rowOf[race.distance] !== undefined ? L.rowOf[race.distance] : L.lastRow;
  L.FT = '$B$' + L.rN;
  L.cleanSel = [];
  L.rows.forEach(function (row, i) {
    if (!(row.isFree && i > 0)) return;
    var x = { i: i, row: row };
    // (2.36.0) Γιάρδες με mark15: η απόσταση του τμήματος από τη θέση του «15» (16.4 yd), για τους τύπους της καθαρής κολύμβησης.
    if (swimYdMark_(race)) x.len = Math.round((swimPos_(race, row.d) - swimPos_(race, row.prevD)) * 1e6) / 1e6;
    L.cleanSel.push(x);
  });

  swimLayoutHeader_(L);
  swimLayoutTiles_(L, false);
  swimLayoutStart_(L);
  swimLayoutTiming_(L);
  swimLayoutPer50_(L);
  swimLayoutTurns_(L);
  swimLayoutFinish_(L);
  swimLayoutFree_(L);
  swimLayoutComposition_(L);
  swimLayoutTiles_(L, true);
  if (extras.pb || extras.elite) swimLayoutCompare_(L);
  if (extras.benchmarks) swimLayoutBenchmarks_(L);
  swimLayoutExtras_(L);
  swimLayoutVersusGraphic_(L);
  swimLayoutFinalsMetrics_(L);
  swimLayoutFinalFrame_(L);
  swimLayoutCharts_(L);
  swimLayoutTech_(L, L.cur);

  layout.T0 = L.T0;
  layout.lastRow = Math.max(L.cur + 2, L.g.maxRow + 1);
  layout.lastCol = L.WIDE;
  return layout;
}

/** Τίτλος, αθλητής, αγώνισμα (γραμμές 1-6). */
function swimLayoutHeader_(L) {
  var g = L.g, W = L.WIDE;
  g.set(1, 1, 'SWIMMING RACE ANALYSIS', { bold: true, size: 18, color: SWIM_COLORS.titleText, bg: SWIM_COLORS.title });
  for (var c = 2; c <= W; c++) g.set(1, c, '', { bg: SWIM_COLORS.title });
  g.merge(1, 1, 1, W);
  g.rowHeights[1] = 40;
  g.set(2, 1, swimT_('Κ.Ο.Ε. · Ανάλυση αγώνα με Kinovea'), { size: 9, color: SWIM_COLORS.subText, bg: SWIM_COLORS.title });
  for (c = 2; c <= W; c++) g.set(2, c, '', { bg: SWIM_COLORS.title });
  g.merge(2, 1, 2, 10);
  g.set(2, 11, '', { size: 9, color: SWIM_COLORS.subText, bg: SWIM_COLORS.title, align: 'right', fmt: '@' });
  g.merge(2, 11, 2, W);
  g.rowHeights[2] = 22;
  for (c = 1; c <= W; c++) g.set(3, c, '', { bg: SWIM_COLORS.accent });
  g.rowHeights[3] = 4;
  g.rowHeights[4] = 8;

  g.set(5, 1, '', { bold: true, size: 18, color: SWIM_COLORS.title, fmt: '@' });
  g.merge(5, 1, 5, 8);
  g.set(5, 9, '', { bold: true, size: 13, color: SWIM_COLORS.title, align: 'right', fmt: '@' });
  g.merge(5, 9, 5, W);
  g.rowHeights[5] = 30;
  g.set(6, 1, '', { size: 10, color: SWIM_COLORS.dim, fmt: '@' });
  g.merge(6, 1, 6, 8);
  g.set(6, 9, '', { size: 10, color: SWIM_COLORS.dim, align: 'right', fmt: '@' });
  g.merge(6, 9, 6, W);
  g.rowHeights[6] = 20;
  g.rowHeights[7] = 10;
  // Πλακίδια (γραμμές 8-10): γράφονται στο τέλος, αλλά τα ύψη τους χρειάζονται από την αρχή για τις σελίδες.
  g.rowHeights[8] = 18;
  g.rowHeights[9] = 34;
  g.rowHeights[10] = 28;
  g.rowHeights[11] = 10;
  L.layout.inputs.header = [
    { r: 5, c: 1, key: 'athlete' }, { r: 5, c: 9, key: 'eventLine' },
    { r: 6, c: 1, key: 'clubLine' }, { r: 6, c: 9, key: 'compLine' }
  ];
  L.layout.inputs.updated = { r: 2, c: 11 };
}

/** KPI σε πλακίδια (γραμμές 8-10): ο ΔΑΚ πρώτος. Οι τύποι χρειάζονται τις θέσεις των πινάκων, γι' αυτό μπαίνουν στο τέλος. */
function swimLayoutTiles_(L, values) {
  var g = L.g, race = L.race;
  // Πρώτα οι ετικέτες (τα ύψη τους χρειάζονται για τις σελίδες), στο τέλος οι τύποι των τιμών.
  var cleanAll = !values ? { sr: '', dps: '' } : (race.strokesPer50 ? swimWhole50Totals_(L) : swimCleanFormulas_(L.cleanSel, L.T0, L.K));
  var r15 = L.rowOf[15];
  var dak = values && L.p50First !== null ? '=IFERROR(AVERAGE(H' + L.p50First + ':H' + L.p50Last + '),"")' : '';
  // 2.9.5: κάτω από τον μέσο όρο ο ΔΑΚ κάθε 50άρι (2 έως 4 50άρια· με περισσότερα, στους πίνακες).
  var dak50 = swimDak50Tile_(L);
  var tiles = [
    { cap: swimT_(dak50 ? 'ΔΑΚ (μ.ο.)' : 'ΔΑΚ'), val: dak, fmt: SWIM_FMT.vel, sub: dak50 ? dak50.sub : swimT_('Δείκτης Απόδοσης Κολύμβησης (μ.ο. 50άρι)'),
      key: 'dak', accent: true },
    { cap: swimT_('ΤΕΛΙΚΟΣ ΧΡΟΝΟΣ'), val: '=IF(' + L.FT + '="","",IF(' + L.FT + '<60,TEXT(' + L.FT + ',"0.00"),INT(' + L.FT + '/60)&":"&TEXT(MOD(' + L.FT + ',60),"00.00")))', fmt: '@', sub: swimT_('λεπτά:δευτερόλεπτα'), key: 'finalText' },
    { cap: swimT_('ΜΕΣΗ ΤΑΧΥΤΗΤΑ'), val: '=IF(' + L.FT + '="","",' + race.distance + L.K + '/' + L.FT + ')', fmt: SWIM_FMT.vel,
      sub: L.yards ? '=IF(' + L.FT + '="","m/s",TEXT(' + race.distance + '/' + L.FT + ',"0.00")&" yd/s")' : 'm/s', key: 'avgVel' },
    { cap: swimT_('ΣΥΧΝΟΤΗΤΑ'), val: cleanAll.sr, fmt: SWIM_FMT.sr, sub: swimT_(race.strokesPer50 ? 'κύκλοι/λεπτό · ολόκληρα 50άρια' : 'κύκλοι/λεπτό · καθαρή κολύμβηση'), key: 'sr' },
    { cap: swimT_('ΜΗΚΟΣ ΧΕΡΙΑΣ'), val: cleanAll.dps, fmt: SWIM_FMT.dps, sub: swimT_(L.yards ? 'm/χεριά (yd: ÷0.9144)' : (race.strokesPer50 ? 'm/χεριά · ολόκληρα 50άρια' : 'm/χεριά · καθαρή κολύμβηση')), key: 'dps' },
    { cap: swimMark15Text_(race, swimT_('ΕΚΚΙΝΗΣΗ 0-15')) + L.U.replace('.', '').toUpperCase(), val: r15 !== undefined ? '=IF(B' + r15 + '="","",B' + r15 + ')' : '', fmt: SWIM_FMT.time, sub: swimT_('δευτερόλεπτα από το σήμα'), key: 'start15' },
    { cap: swimT_('ΣΤΡΟΦΕΣ'), val: values && L.turnFirst !== null ? '=IF(C' + (L.c1 + 1) + '="","",C' + (L.c1 + 1) + ')' : '', fmt: SWIM_FMT.pct, sub: swimMark15Text_(race, swimT_('% του χρόνου (-5/+15)')), key: 'turnsPct' }
  ];
  tiles.forEach(function (t, i) {
    var c = 1 + 2 * i;
    L.layout.kpi[t.key] = { r: 9, c: c };
    if (values) { g.set(9, c, t.val); return; }
    var bg = t.accent ? SWIM_COLORS.kpiDak : SWIM_COLORS.kpi;
    g.set(8, c, t.cap, { bold: true, size: 8, color: SWIM_COLORS.dim, bg: bg, align: 'center', wrap: true });
    g.set(8, c + 1, '', { bg: bg });
    g.merge(8, c, 8, c + 1);
    g.set(9, c, '', { bold: true, size: 20, color: t.accent ? SWIM_COLORS.dakText : SWIM_COLORS.title, bg: bg, align: 'center', fmt: t.fmt });
    g.set(9, c + 1, '', { bg: bg });
    g.merge(9, c, 9, c + 1);
    g.set(10, c, t.sub, { size: 8, color: SWIM_COLORS.dim, bg: bg, align: 'center', wrap: true });
    g.set(10, c + 1, '', { bg: bg });
    g.merge(10, c, 10, c + 1);
  });
  g.rowHeights[8] = 18;
  g.rowHeights[9] = 34;
  // Ο τύπος των 50άρι μετρά για μία γραμμή: το ύψος από το κείμενο που θα δείξει (ίδιο και στα δύο περάσματα).
  g.rowHeights[10] = dak50 ? Math.max(28, Math.ceil(dak50.height / SWIM_FONT_SCALE)) : 28;
  if (!values) return;
  L.layout.kpi.finalTime = { r: L.rN, c: 2 };
  L.layout.kpi.totalStrokes = L.p50Total ? { r: L.p50Total, c: 4 } : null;
}

/** (2.9.5) Τακτικό αριθμητικό ενός 50άρι: «1ο», «2ο» … (στα αγγλικά «1st», «2nd», «3rd», «4th» …). */
function swimOrdinal_(n) {
  if (SWIM_LANG_ !== 'en') return n + 'ο';
  var t = n % 100, u = n % 10;
  return n + (t >= 11 && t <= 13 ? 'th' : (u === 1 ? 'st' : (u === 2 ? 'nd' : (u === 3 ? 'rd' : 'th'))));
}

/** (2.9.5) Ο ΔΑΚ κάθε 50άρι σε μία γραμμή: [{ k (το πολλοστό 50άρι), v }] → «1ο 1.23 · 2ο 1.31» (χωρίς τιμή: «–»). */
function swimDak50Text_(list) {
  return list.map(function (x) {
    return swimOrdinal_(x.k) + ' ' + (x.v === null || x.v === undefined || !isFinite(x.v) ? '–' : swimQuickFixed_(x.v, 2));
  }).join(' · ');
}

/**
 * (2.9.5) Το κείμενο κάτω από τον μέσο όρο στο πλακίδιο του ΔΑΚ: ο ΔΑΚ κάθε 50άρι, από τη στήλη L των χρόνων (στις γραμμές
 * των 50άρι), όταν ο αγώνας έχει 2 έως 4 50άρια. { sub: τύπος του φύλλου, height: px για το κείμενο που θα δείξει } ή null.
 */
function swimDak50Tile_(L) {
  if (!SWIM_DAK50) return null;
  var list = [];
  for (var k = 1; k * 50 <= L.race.distance + 1e-9; k++) if (L.rowOf[k * 50] !== undefined) list.push({ k: k, r: L.rowOf[k * 50] });
  if (list.length < 2 || list.length > 4) return null;
  // Χωρίς καμία τιμή (π.χ. χωρίς χεριές) το κείμενο όπως πριν.
  var label = swimT_('Δείκτης Απόδοσης Κολύμβησης (μ.ο. 50άρι)');
  var parts = list.map(function (x) {
    var o = swimOrdinal_(x.k);
    return 'IF(ISNUMBER(L' + x.r + '),"' + o + ' "&TEXT(L' + x.r + ',"0.00"),"' + o + ' –")';
  });
  // Ως δύο 50άρια σε κάθε γραμμή (τρία ή τέσσερα: δύο γραμμές, χωρίς να κόβεται κάπου αλλού).
  var lines = function (items, sep, br) { return items.length > 2 ? items.slice(0, 2).join(sep) + br + items.slice(2).join(sep) : items.join(sep); };
  var refs = list.map(function (x) { return 'L' + x.r; }).join(',');
  var width = swimColumnWidth_(1) + swimColumnWidth_(2);
  // Το πιο φαρδύ κείμενο: ΔΑΚ με δύο ψηφία (π.χ. 12.40 σε πισίνα 50μ.).
  var sample = lines(list.map(function (x) { return swimDak50Text_([{ k: x.k, v: 88.88 }]); }), ' · ', '\n');
  return {
    sub: '=IF(COUNT(' + refs + ')=0,"' + label.replace(/"/g, '""') + '",' + lines(parts, '&" · "&', '&CHAR(10)&') + ')',
    height: Math.max(swimTextHeight_(sample, width, 8, false), swimTextHeight_(label, width, 8, false))
  };
}

/**
 * 2.27.0: η είσοδος της εκκίνησης είναι του κεφαλιού (Kinovea 2.41.0, manual.entryHead)· σε ανάλυση πριν από αυτό, των χεριών.
 */
function swimEntryHead_(race) {
  return !!(race && race.manual && race.manual.entryHead === true);
}

/**
 * (2.21.0) Οι στήλες της εκκίνησης με τη σειρά που γίνονται τα γεγονότα (αντίδραση → βατήρας → πτήση → είσοδος → κάτω από το νερό →
 * έξοδος → 15), μαζί οι ταχύτητες των φάσεων (2.20.0) εκεί που τελειώνει η καθεμιά· όχι η είσοδος των ισχίων ούτε οι ταχύτητες
 * ισχίων και ποδιών. [κλειδί, είδος, μορφή, τίτλος]· 'formula': τύπος του φύλλου.
 */
function swimStartColumns_(U, head, race) {
  // 2.27.0: η είσοδος του κεφαλιού (Kinovea 2.41.0: manual.entryHead, entryDistHead, entryVelHead)· οι αναλύσεις πριν από αυτό με
  // την είσοδο των χεριών όπως ήταν.
  return [
    ['reaction', 'manual', SWIM_FMT.time, swimT_('Χρόνος Αντίδρασης – πρώτη κίνηση (sec)')],
    ['blockTime', 'auto', SWIM_FMT.time, swimT_('Χρόνος Πάνω στον βατήρα (sec)')],
    ['flightTime', 'auto', SWIM_FMT.time, swimT_('Πτήση: βατήρας → είσοδος (sec)')],
    ['entryTime', 'auto', SWIM_FMT.time, head ? swimT_('Χρόνος έως την είσοδο του κεφαλιού (sec)') : swimT_('Χρόνος έως την είσοδο (sec)')],
    head ? ['entryDistHead', 'manual', SWIM_FMT.vel, swimTF_('Απόσταση εισόδου (κεφάλι) ({0})', U)]
      : ['entryDistHands', 'manual', SWIM_FMT.vel, swimTF_('Απόσταση εισόδου (Χέρια) ({0})', U)],
    head ? ['entryVelHead', 'manual', SWIM_FMT.vel, swimT_('Ταχύτητα εισόδου (κεφάλι) (m/s)')]
      : ['entryVelHands', 'manual', SWIM_FMT.vel, swimT_('Ταχύτητα εισόδου (Χέρια) (m/s)')],
    ['sigEntryVel', 'auto', SWIM_FMT.vel, head ? swimT_('Ταχύτητα: σήμα → είσοδος κεφαλιού (m/s)') : swimT_('Ταχύτητα: σήμα → είσοδος χεριών (m/s)')],
    ['kicks', 'auto', SWIM_FMT.int, swimT_('Υποβρύχιοι Δελφινισμοί')],
    ['underwaterTime', 'auto', SWIM_FMT.time, swimT_('Χρόνος έως την έξοδο από το νερό (sec)')],
    ['underwaterDist', 'manual', SWIM_FMT.vel, swimTF_('Απόσταση κάτω από το νερό ({0})', U)],
    ['breakoutDist', 'manual', SWIM_FMT.vel, swimTF_('Απόσταση Εξόδου από το νερό (κεφάλι) ({0})', U)],
    ['entryBreakoutVel', 'auto', SWIM_FMT.vel, swimT_('Ταχύτητα: είσοδος → έξοδος (m/s)')],
    ['signalBreakoutVel', 'auto', SWIM_FMT.vel, swimT_('Μέση ταχύτητα από το σήμα έως την έξοδο (m/s)')],
    // (2.36.0) Στις γιάρδες με mark15 το σημάδι των 15 μ. (16.4yd).
    ['t15', 'formula', SWIM_FMT.time, swimMark15Text_(race, swimTF_('Χρόνος 15{0} (sec)', U))],
    ['breakout15Vel', 'auto', SWIM_FMT.vel, swimMark15Text_(race, swimTF_('Ταχύτητα: έξοδος → 15{0} (m/s)', U))]
  ];
}

function swimLayoutStart_(L) {
  var g = L.g, U = L.U, r0 = L.startRow;
  g.section(r0, swimT_('Εκκίνηση (χρόνοι από το σήμα εκκίνησης)'), L.LAST);
  var defs = swimStartColumns_(U, swimEntryHead_(L.race), L.race);
  g.headers(r0 + 1, defs.map(function (d) { return d[3]; }));
  var rv = r0 + 2;
  // Η στήλη κάθε τιμής (για τους τύπους της σύγκρισης, swimLayoutCompare_).
  L.startCol = {};
  defs.forEach(function (d, i) { L.startCol[d[0]] = i + 1; });
  var at = function (key) { return swimColLetter_(L.startCol[key]) + rv; };
  L.layout.inputs.start = [];
  defs.forEach(function (d, i) {
    var c = i + 1, key = d[0];
    if (key === 't15') {
      var r15 = L.rowOf[15];
      g.set(rv, c, r15 !== undefined ? '=IF(B' + r15 + '="","",B' + r15 + ')' : '', swimF_(SWIM_FMT.time, 'formula'));
      return;
    }
    if (!SWIM_STRICT_VALUES && key === 'signalBreakoutVel') {
      g.set(rv, c, '=IF(OR(' + at('underwaterDist') + '="",' + at('underwaterTime') + '="",' + at('underwaterTime') + '=0),"",' +
        at('underwaterDist') + L.K + '/' + at('underwaterTime') + ')', swimF_(SWIM_FMT.vel, 'formula'));
      return;
    }
    if (!SWIM_STRICT_VALUES && key === 'flightTime') {
      g.set(rv, c, '=IF(OR(' + at('blockTime') + '="",' + at('entryTime') + '=""),"",' + at('entryTime') + '-' + at('blockTime') + ')',
        swimF_(SWIM_FMT.time, 'formula'));
      return;
    }
    // 2.15.0 (SWIM_STRICT_VALUES): η μέση ταχύτητα σήμα → έξοδος και η πτήση τιμές του προγράμματος, όχι τύποι.
    g.set(rv, c, '', swimF_(d[2], d[1] === 'auto' ? 'auto' : 'input'));
    L.layout.inputs.start.push({ r: rv, c: c, key: key, kind: d[1] });
  });
  g.box(r0 + 1, 1, rv, 15);
  L.startValues = rv;
}

function swimLayoutTiming_(L) {
  var g = L.g, race = L.race, analysis = L.analysis, rows = L.rows, T0 = L.T0, U = L.U, K = L.K;
  var sec = T0 - 2;
  g.section(sec, swimT_('Χρόνοι & Χεριές (Timing Data)'), L.WIDE);
  var labels = [
    'Distance (' + (L.yards ? 'yd' : 'm') + ')', 'Time (s)', 'Vel (m/s)', 'Dif Time 25', 'Dif 50', swimMark15Text_(race, 'Turn time -5/+15'),
    'Swolf / Total Strokes by 50', swimT_('Χεριές τμήματος'), 'StrRate (Cycles/min)', 'Distance Per Stroke (m/stroke)',
    // 2.9.5: στη στήλη L ο ΔΑΚ κάθε 50άρι (στη γραμμή όπου τελειώνει, από τον πίνακα «Ανά 50») αντί για τη μέση ταχύτητα από την εκκίνηση.
    // 2.11.0: μία στήλη συχνότητας (η StrRate, swimSrFormula_)· το μήκος κύκλου στη θέση της «SR από χρόνους χεριών».
    swimT_('Χρόνος τμήματος (s)'), SWIM_DAK50 ? swimT_('ΔΑΚ 50άρι') : swimT_('Μέση ταχύτητα από εκκίνηση (m/s)'), swimT_('Μήκος κύκλου SL (m/κύκλο)'),
    swimT_('Στυλ')
  ];
  if (L.yards) labels.push('Vel (yd/s)', swimT_('DPS (yd/χεριά)'));
  g.headers(T0 - 1, labels);

  var rowOf = L.rowOf, dist = race.distance;
  var all25 = true;
  for (var d25 = 25; d25 <= dist + 1e-9; d25 += 25) if (rowOf[d25] === undefined) { all25 = false; break; }

  var prev25 = null, prev50 = null;
  rows.forEach(function (row, i) {
    var r = T0 + i;
    var p = r - 1;
    var B = 'B' + r, Bp = 'B' + p;
    // (2.36.0) Στις γιάρδες με mark15 το «15» κάθε μήκους στη θέση του (16.4 yd): οι ταχύτητες της στήλης C (και O) από τη στήλη A.
    var pos = swimPos_(race, row.d);
    g.set(r, 1, pos, swimF_(pos !== row.d ? '0.0' : null, 'label'));
    g.set(r, 2, '', swimF_(SWIM_FMT.time, 'input'));

    // Ταχύτητα τμήματος. Στα τμήματα εκκίνησης / στροφής / τελευταίων 5μ. (πορτοκαλί) είναι συμβατική:
    // το σημείο στον τοίχο είναι η επαφή (χέρια ή πόδια), όχι το κεφάλι, και περιέχει γλίστρημα, περιστροφή ή υποβρύχια φάση.
    var velFmt = swimF_(SWIM_FMT.vel, 'formula');
    if (!row.isFree) velFmt.bg = SWIM_COLORS.phase;
    if (i === 0) g.set(r, 3, '=IF(' + B + '="","",A' + r + K + '/' + B + ')', velFmt);
    else g.set(r, 3, '=IF(OR(' + B + '="",' + Bp + '=""),"",(A' + r + '-A' + p + ')' + K + '/(' + B + '-' + Bp + '))', velFmt);

    var on25 = Math.abs(row.d / 25 - Math.round(row.d / 25)) < 1e-9;
    if (all25 && on25) {
      if (prev25 === null) g.set(r, 4, '=IF(' + B + '="","",' + B + ')', swimF_(SWIM_FMT.time, 'formula'));
      else g.set(r, 4, '=IF(OR(' + B + '="",B' + prev25 + '=""),"",' + B + '-B' + prev25 + ')', swimF_(SWIM_FMT.time, 'formula'));
      prev25 = r;
    } else {
      g.set(r, 4, '', swimF_(null, 'formula'));
    }

    var on50 = Math.abs(row.d / 50 - Math.round(row.d / 50)) < 1e-9;
    if (on50) {
      if (prev50 === null) g.set(r, 5, '=IF(' + B + '="","",' + B + ')', swimF_(SWIM_FMT.time, 'formula'));
      else g.set(r, 5, '=IF(OR(' + B + '="",B' + prev50 + '=""),"",' + B + '-B' + prev50 + ')', swimF_(SWIM_FMT.time, 'formula'));
    } else {
      g.set(r, 5, '', swimF_(null, 'formula'));
    }

    // Στροφή -5/+15
    var turnFormula = '';
    analysis.turnWalls.forEach(function (wall) {
      if (Math.abs(row.d - (wall + 15)) < 1e-9 && rowOf[wall - 5] !== undefined) {
        var q = rowOf[wall - 5];
        turnFormula = '=IF(OR(' + B + '="",B' + q + '=""),"",' + B + '-B' + q + ')';
      }
    });
    g.set(r, 6, turnFormula, swimF_(SWIM_FMT.time, 'formula'));

    // Swolf / σύνολο χεριών ανά 50
    if (on50) {
      var a = prev50 === null ? T0 : prev50 + 1;
      g.set(r, 7, '=IF(' + swimStrokesMissing_(race, 'H' + a + ':H' + r) + ',"",SUM(H' + a + ':H' + r + '))', swimF_(SWIM_FMT.strokes, 'formula'));
      if (p >= a && p >= T0) {
        g.set(p, 7, '=IF(OR(E' + r + '="",G' + r + '=""),"",E' + r + '+G' + r + ')', swimF_(SWIM_FMT.time, 'formula'));
      }
      prev50 = r;
    } else if (!g.get(r, 7)) {
      g.set(r, 7, '', swimF_(null, 'formula'));
    }

    g.set(r, 8, '', swimF_(SWIM_FMT.strokes, 'input'));

    if (row.isFree && i > 0) {
      g.set(r, 9, swimSrFormula_(r, row), swimF_(SWIM_FMT.sr, 'formula'));
      // 2.19.0: το μήκος κύκλου (M) = ταχύτητα (C) × 60 ÷ συχνότητα (I), η απόσταση ανά χεριά (J) το μισό του στο ελεύθερο / ύπτιο.
      var perCycle = 'IF(OR(N' + r + '="fs",N' + r + '="bk"),2,1)';
      var noRate = 'OR(NOT(ISNUMBER(I' + r + ')),I' + r + '=0,NOT(ISNUMBER(C' + r + ')))';
      g.set(r, 10, '=IF(' + noRate + ',"",C' + r + '*60/I' + r + '/' + perCycle + ')', swimF_(SWIM_FMT.dps, 'formula'));
      g.set(r, 13, '=IF(' + noRate + ',"",C' + r + '*60/I' + r + ')', swimF_(SWIM_FMT.dps, 'formula'));
      if (L.yards) g.set(r, 16, '=IF(OR(NOT(ISNUMBER(I' + r + ')),I' + r + '=0,NOT(ISNUMBER(O' + r + '))),"",O' + r + '*60/I' + r + '/' + perCycle + ')', swimF_(SWIM_FMT.dps, 'formula'));
    } else {
      g.set(r, 9, '', swimF_(null, 'formula'));
      g.set(r, 10, '', swimF_(null, 'formula'));
      g.set(r, 13, '', swimF_(null, 'formula'));
      if (L.yards) g.set(r, 16, '', swimF_(null, 'formula'));
    }

    if (i === 0) g.set(r, 11, '=IF(' + B + '="","",' + B + ')', swimF_(SWIM_FMT.time, 'formula'));
    else g.set(r, 11, '=IF(OR(' + B + '="",' + Bp + '=""),"",' + B + '-' + Bp + ')', swimF_(SWIM_FMT.time, 'formula'));
    // Ο ΔΑΚ των 50άρι μπαίνει στις γραμμές τους από τον πίνακα «Ανά 50» (swimLayoutPer50_).
    if (SWIM_DAK50) g.set(r, 12, '', swimF_(SWIM_FMT.vel, 'formula'));
    else g.set(r, 12, '=IF(' + B + '="","",A' + r + K + '/' + B + ')', swimF_(SWIM_FMT.vel, 'formula'));
    g.set(r, 14, row.style, { color: '#777777', align: 'center', size: 9 });
    if (L.yards) {
      var vy = swimF_(SWIM_FMT.vel, 'formula');
      if (!row.isFree) vy.bg = SWIM_COLORS.phase;
      if (i === 0) g.set(r, 15, '=IF(' + B + '="","",A' + r + '/' + B + ')', vy);
      else g.set(r, 15, '=IF(OR(' + B + '="",' + Bp + '=""),"",(A' + r + '-A' + p + ')/(' + B + '-' + Bp + '))', vy);
    }
  });
  g.box(T0 - 1, 1, L.lastRow, L.yards ? 16 : 14);
  L.layout.inputs.times = { col: 2, row: T0, n: L.n };
  L.layout.inputs.strokes = { col: 8, row: T0, n: L.n };
  // 2.11.0: η συχνότητα (στήλη I) γράφεται σε κάθε ενημέρωση, με τη συχνότητα από τους χρόνους των χεριών μέσα στον τύπο.
  L.layout.inputs.sr = { col: 9, row: T0, n: L.n };
  L.cur = L.lastRow + 2;
}

function swimLayoutPer50_(L) {
  var g = L.g, race = L.race, rowOf = L.rowOf, T0 = L.T0, U = L.U, K = L.K, cur = L.cur;
  var dist = race.distance;
  var fifties = [];
  for (var k50 = 1; k50 * 50 <= dist + 1e-9; k50++) {
    if (rowOf[k50 * 50] !== undefined) fifties.push(k50);
  }
  L.p50First = null; L.p50Last = null; L.p50Total = null;
  L.per50Rows = {};
  L.layout.per50 = null;
  if (!fifties.length) return;
  cur = swimKeep_(L, cur, 'per50');
  var lab50 = '50' + U;
  g.section(cur, swimTF_('Ανά 50{0} · ΔΑΚ (Δείκτης Απόδοσης Κολύμβησης)', U), L.LAST);
  var headers = [lab50, swimTF_('Χρόνος {0} (s)', lab50), swimT_('Χρόνος (σωρευτικός)'), swimTF_('Χεριές {0}', lab50),
    swimT_('StrRate καθαρής κολύμβησης (Cycles/min)'), swimT_('DPS καθαρής κολύμβησης (m/stroke)'), 'Swolf', swimT_('ΔΑΚ'),
    swimT_('Μέση ταχύτητα (m/s)'), swimT_('Διαφορά από προηγ. 50 (s)'), swimTF_('Χρόνος 100{0} (s)', U), swimT_('SL καθαρής κολύμβησης (m/κύκλο)'),
    swimT_('Στυλ')];
  if (L.yards) headers.push(swimT_('ΔΑΚ ανά 10yd'), swimT_('Μέση ταχύτητα (yd/s)'));
  g.headers(cur + 1, headers);
  var r50 = cur + 2;
  L.p50First = r50;
  fifties.forEach(function (k, idx) {
    var dEnd = k * 50, dStart = dEnd - 50;
    var re = rowOf[dEnd];
    var rs = dStart === 0 ? null : rowOf[dStart];
    var x = r50 + idx;
    var Be = 'B' + re;
    L.per50Rows[dEnd] = x;
    g.set(x, 1, dStart + '-' + dEnd, swimF_('@', 'label'));
    if (rs === null) g.set(x, 2, '=IF(' + Be + '="","",' + Be + ')', swimF_(SWIM_FMT.time, 'formula'));
    else if (rs !== undefined) g.set(x, 2, '=IF(OR(' + Be + '="",B' + rs + '=""),"",' + Be + '-B' + rs + ')', swimF_(SWIM_FMT.time, 'formula'));
    else g.set(x, 2, '', swimF_(SWIM_FMT.time, 'formula'));
    g.set(x, 3, '=IF(' + Be + '="","",' + Be + ')', swimF_(SWIM_FMT.time, 'formula'));
    var a = rs === null ? T0 : (rs !== undefined ? rs + 1 : null);
    if (a !== null) g.set(x, 4, '=IF(' + swimStrokesMissing_(race, 'H' + a + ':H' + re) + ',"",SUM(H' + a + ':H' + re + '))', swimF_(SWIM_FMT.strokes, 'formula'));
    else g.set(x, 4, '', swimF_(null, 'formula'));
    // Συχνότητα / μήκος χεριάς του 50: μόνο από την καθαρή κολύμβηση (όχι από όλο το 50, που περιέχει
    // την υποβρύχια φάση της εκκίνησης ή της στροφής και θα έδινε μικρότερη συχνότητα και μεγαλύτερο DPS).
    var sel50 = L.cleanSel.filter(function (x) { return x.row.prevD >= dStart - 1e-9 && x.row.d <= dEnd + 1e-9; });
    var clean50 = race.strokesPer50 ? swimWhole50Formulas_(x, swimStyleAt_(race, dEnd), K) : swimCleanFormulas_(sel50, T0, K);
    g.set(x, 5, clean50.sr, swimF_(SWIM_FMT.sr, 'formula'));
    g.set(x, 6, clean50.dps, swimF_(SWIM_FMT.dps, 'formula'));
    g.set(x, 7, '=IF(OR(B' + x + '="",D' + x + '=""),"",B' + x + '+D' + x + ')', swimF_(SWIM_FMT.time, 'formula'));
    var dakFmt = swimF_(SWIM_FMT.vel, 'formula');
    dakFmt.bg = SWIM_COLORS.kpiDak; dakFmt.bold = true; dakFmt.color = SWIM_COLORS.dakText;
    g.set(x, 8, swimDakFormula_(race, rowOf, dStart, false), dakFmt);
    // 2.9.5: ο ΔΑΚ του 50άρι και στη στήλη L των χρόνων, στη γραμμή όπου τελειώνει (η τιμή του H αυτού του πίνακα).
    if (SWIM_DAK50) g.set(re, 12, '=IF(H' + x + '="","",H' + x + ')', dakFmt);
    g.set(x, 9, '=IF(OR(B' + x + '="",B' + x + '=0),"",50' + K + '/B' + x + ')', swimF_(SWIM_FMT.vel, 'formula'));
    if (idx > 0) g.set(x, 10, '=IF(OR(B' + x + '="",B' + (x - 1) + '=""),"",B' + x + '-B' + (x - 1) + ')', swimF_(SWIM_FMT.time, 'formula'));
    else g.set(x, 10, '', swimF_(null, 'formula'));
    if (k % 2 === 0) {
      var rPrev100 = dEnd - 100 === 0 ? null : rowOf[dEnd - 100];
      if (rPrev100 === null) g.set(x, 11, '=IF(' + Be + '="","",' + Be + ')', swimF_(SWIM_FMT.time, 'formula'));
      else if (rPrev100 !== undefined) g.set(x, 11, '=IF(OR(' + Be + '="",B' + rPrev100 + '=""),"",' + Be + '-B' + rPrev100 + ')', swimF_(SWIM_FMT.time, 'formula'));
      else g.set(x, 11, '', swimF_(null, 'formula'));
    } else {
      g.set(x, 11, '', swimF_(null, 'formula'));
    }
    g.set(x, 12, clean50.sl, swimF_(SWIM_FMT.dps, 'formula'));
    g.set(x, 13, swimStyleAt_(race, dEnd), { color: '#777777', align: 'center', size: 9 });
    if (L.yards) {
      g.set(x, 14, swimDakFormula_(race, rowOf, dStart, true), dakFmt);
      g.set(x, 15, '=IF(OR(B' + x + '="",B' + x + '=0),"",50/B' + x + ')', swimF_(SWIM_FMT.vel, 'formula'));
    }
    L.p50Last = x;
  });
  // Σύνολο / μέσοι όροι
  var t = L.p50Last + 1, f = L.p50First, l = L.p50Last;
  var lab = swimF_(null, 'label');
  g.set(t, 1, swimT_('Σύνολο'), lab);
  // 2.15.0 (SWIM_STRICT_VALUES): τα σύνολα μόνο όταν υπάρχουν όλα τα 50άρια (αλλιώς ένα μέρος του αγώνα ως σύνολο).
  var allOf = function (rng) { return SWIM_STRICT_VALUES && !race.strokesPer50 ? 'COUNT(' + rng + ')<ROWS(' + rng + ')' : 'COUNT(' + rng + ')=0'; };
  g.set(t, 2, '=IF(' + allOf('B' + f + ':B' + l) + ',"",SUM(B' + f + ':B' + l + '))', swimF_(SWIM_FMT.time, 'formula'));
  g.set(t, 4, '=IF(' + allOf('D' + f + ':D' + l) + ',"",SUM(D' + f + ':D' + l + '))', swimF_(SWIM_FMT.strokes, 'formula'));
  g.set(t, 7, '=IF(COUNT(G' + f + ':G' + l + ')=0,"",AVERAGE(G' + f + ':G' + l + '))', swimF_(SWIM_FMT.time, 'formula'));
  var dakAvg = swimF_(SWIM_FMT.vel, 'formula');
  dakAvg.bg = SWIM_COLORS.kpiDak; dakAvg.bold = true; dakAvg.color = SWIM_COLORS.dakText;
  g.set(t, 8, '=IFERROR(AVERAGE(H' + f + ':H' + l + '),"")', dakAvg);
  for (var c = 3; c <= 13; c++) if (!g.get(t, c)) g.set(t, c, '', swimF_(null, 'formula'));
  L.p50Total = t;
  L.layout.per50 = { first: L.p50First, last: L.p50Last, total: t };
  g.box(cur + 1, 1, t, L.yards ? 15 : 13);
  swimKeepEnd_(L, 'per50', t, r50 + 2);
  L.cur = t + 2;
}

/**
 * (2.21.0) Οι στήλες του πίνακα των στροφών με τη σειρά που γίνονται τα γεγονότα: ο τοίχος και το είδος της στροφής, η προσέγγιση
 * (-5 → τοίχος, τελευταία χεριά → τοίχος), η στροφή, το κάτω από το νερό (χρόνος, δελφινισμοί, έξοδος, ταχύτητα), μετά τα +15 (χρόνος,
 * ταχύτητα από την έξοδο) και στο τέλος τα σύνολα -5/+15. Οι τύποι και η σύγκριση παίρνουν τη στήλη από εδώ.
 */
var SWIM_TURN_COL = { wall: 1, kind: 2, in5: 3, gap: 4, turnTime: 5, uwTime: 6, kicks: 7, uwDist: 8, uwSpeed: 9, out15: 10, bo15: 11,
  inOut: 12, inOutVel: 13, pct: 14 };

/** Το γράμμα της στήλης του πίνακα των στροφών (SWIM_TURN_COL). */
function swimTurnColL_(key) {
  return swimColLetter_(SWIM_TURN_COL[key]);
}

function swimLayoutTurns_(L) {
  var g = L.g, race = L.race, analysis = L.analysis, rowOf = L.rowOf, U = L.U, K = L.K, cur = L.cur, TC = SWIM_TURN_COL;
  L.layout.inputs.turns = [];
  L.turnFirst = null; L.turnLast = null;
  L.turnRows = {};
  if (!analysis.turnWalls.length) { L.layout.turnRows = { first: null, last: null }; return; }
  cur = swimKeep_(L, cur, 'turns');
  g.section(cur, swimT_('Στροφές'), L.LAST);
  var head = [];
  head[TC.wall] = swimTF_('Τοίχος ({0})', U);
  head[TC.kind] = swimT_('Είδος στροφής');
  head[TC.in5] = swimTF_('Χρόνος προσέγγισης 5{0} (s)', U);
  head[TC.gap] = swimT_('Τελευταία χεριά → τοίχος (s)');
  head[TC.turnTime] = swimT_('Χρόνος στροφής (s)');
  head[TC.uwTime] = swimT_('Χρόνος κάτω από το νερό (s)');
  head[TC.kicks] = swimT_('Δελφινισμοί');
  head[TC.uwDist] = swimTF_('Μέτρα κάτω από το νερό ({0})', U);
  head[TC.uwSpeed] = swimT_(SWIM_TURN_UW_SPEED ? 'Υποβρύχια ταχύτητα: αποκόλληση → έξοδος (m/s)' : 'Μέση ταχύτητα από στροφή έως έξοδο (m/s)');
  // (2.36.0) Στις γιάρδες με mark15 το +15 είναι το σημάδι των 15 μ. (+16.4yd).
  head[TC.out15] = swimMark15Text_(race, swimTF_('Τοίχος → κεφάλι στα +15{0} (s)', U));
  head[TC.bo15] = swimMark15Text_(race, swimTF_('Ταχύτητα: έξοδος → +15{0} (m/s)', U));
  head[TC.inOut] = swimMark15Text_(race, swimTF_('Χρόνος -5/+15{0} (s)', U));
  head[TC.inOutVel] = swimMark15Text_(race, swimTF_('Μέση ταχύτητα -5/+15{0} (m/s)', U));
  head[TC.pct] = swimT_('Ποσοστό στον τελικό χρόνο');
  g.headers(cur + 1, head.slice(1).concat(['']));
  // Το ποσοστό, τελευταίο, στις στήλες 14–15.
  g.merge(cur + 1, TC.pct, cur + 1, TC.pct + 1);
  var L_ = function (key, r) { return swimTurnColL_(key) + r; };
  var rt = cur + 2;
  L.turnFirst = rt;
  analysis.turnWalls.forEach(function (wall, idx) {
    var x = rt + idx;
    var turn = analysis.turns[idx];
    var rw = rowOf[wall], rm5 = rowOf[wall - 5], rp15 = rowOf[wall + 15];
    L.turnRows[wall] = x;
    g.set(x, TC.wall, wall, swimF_(null, 'label'));
    g.set(x, TC.kind, swimTurnKindLabel_(turn), { color: '#555555', align: 'center', size: 9, bg: SWIM_COLORS.label });
    if (rw !== undefined && rm5 !== undefined) g.set(x, TC.in5, '=IF(OR(B' + rw + '="",B' + rm5 + '=""),"",B' + rw + '-B' + rm5 + ')', swimF_(SWIM_FMT.time, 'formula'));
    else g.set(x, TC.in5, '', swimF_(null, 'formula'));
    g.set(x, TC.gap, '', swimF_(SWIM_FMT.time, 'auto'));
    g.set(x, TC.turnTime, '', swimF_(SWIM_FMT.time, 'auto'));
    g.set(x, TC.uwTime, '', swimF_(SWIM_FMT.time, 'auto'));
    g.set(x, TC.kicks, '', swimF_(SWIM_FMT.int, 'auto'));
    g.set(x, TC.uwDist, '', swimF_(SWIM_FMT.vel, 'input'));
    // (2.15.0) Η υποβρύχια ταχύτητα όπως τη μετρά το Kinovea: (απόσταση εξόδου − κεφάλι στην αποκόλληση) / (έξοδος − αποκόλληση)·
    // όχι πια μέτρα / χρόνος από τον τοίχο (20–25% γρηγορότερη με έξοδο στα 9–10μ., έως 60% στα 4–5μ.) ούτε από απόσταση που είναι
    // εκτίμηση από τους χρόνους.
    if (SWIM_TURN_UW_SPEED) g.set(x, TC.uwSpeed, '', swimF_(SWIM_FMT.vel, 'auto'));
    else g.set(x, TC.uwSpeed, '=IF(OR(' + L_('uwDist', x) + '="",' + L_('uwTime', x) + '="",' + L_('uwTime', x) + '=0),"",' + L_('uwDist', x) + K + '/' + L_('uwTime', x) + ')', swimF_(SWIM_FMT.vel, 'formula'));
    if (rp15 !== undefined && rw !== undefined) g.set(x, TC.out15, '=IF(OR(B' + rp15 + '="",B' + rw + '=""),"",B' + rp15 + '-B' + rw + ')', swimF_(SWIM_FMT.time, 'formula'));
    else g.set(x, TC.out15, '', swimF_(null, 'formula'));
    // 2.20.0: η ταχύτητα από την έξοδο ως το κεφάλι στα +15 (του Kinovea).
    g.set(x, TC.bo15, '', swimF_(SWIM_FMT.vel, 'auto'));
    if (rp15 !== undefined && rm5 !== undefined) g.set(x, TC.inOut, '=IF(OR(B' + rp15 + '="",B' + rm5 + '=""),"",B' + rp15 + '-B' + rm5 + ')', swimF_(SWIM_FMT.time, 'formula'));
    else g.set(x, TC.inOut, '', swimF_(null, 'formula'));
    g.set(x, TC.inOutVel, '=IF(OR(' + L_('inOut', x) + '="",' + L_('inOut', x) + '=0),"",20' + K + '/' + L_('inOut', x) + ')', swimF_(SWIM_FMT.vel, 'formula'));
    g.set(x, TC.pct, '=IF(OR(' + L_('inOut', x) + '="",' + L.FT + '=""),"",' + L_('inOut', x) + '/' + L.FT + ')', swimF_(SWIM_FMT.pct, 'formula'));
    g.set(x, TC.pct + 1, '', swimF_(SWIM_FMT.pct, 'formula'));
    g.merge(x, TC.pct, x, TC.pct + 1);
    L.layout.inputs.turns.push({ r: x, wall: wall });
    L.turnLast = x;
  });
  g.box(cur + 1, 1, L.turnLast, 15);
  L.layout.turnRows = { first: L.turnFirst, last: L.turnLast };
  swimKeepEnd_(L, 'turns', L.turnLast, rt + 2);
  L.cur = L.turnLast + 2;
}

var SWIM_STYLE_NAMES = { fs: 'Ελεύθερο', bk: 'Ύπτιο', br: 'Πρόσθιο', fly: 'Πεταλούδα', im: 'Μικτή' };

/** Το όνομα του στυλ στη γλώσσα του report ("Ελεύθερο", "Freestyle"). */
function swimStyleName_(style) {
  return swimT_(SWIM_STYLE_NAMES[style]);
}

/** "ανάποδη", "ανοιχτή", "αλλαγή" ή "Πεταλούδα → Ύπτιο" στη μικτή. */
function swimTurnKindLabel_(turn) {
  if (!turn) return '';
  if (turn.exchange) return swimT_('αλλαγή σκυταλοδρομίας');
  if (turn.styleIn && turn.styleOut && turn.styleIn !== turn.styleOut)
    return swimStyleName_(turn.styleIn) + ' → ' + swimStyleName_(turn.styleOut);
  return swimT_(turn.flip ? 'ανάποδη' : 'ανοιχτή');
}

function swimLayoutFinish_(L) {
  var g = L.g, race = L.race, rowOf = L.rowOf, U = L.U, K = L.K, cur = L.cur, dist = race.distance, rN = L.rN;
  cur = swimKeep_(L, cur, 'finish');
  g.section(cur, swimT_('Τερματισμός'), L.LAST);
  g.headers(cur + 1, [swimTF_('Χρόνος τελευταίων 15{0} (s)', U), swimTF_('Χρόνος τελευταίων 5{0} (s)', U), swimTF_('Χεριές τελευταίων 5{0}', U),
    swimT_('Προσέγγιση τοίχου σε sec (τελευταία χεριά)'), swimTF_('Προσέγγιση τοίχου σε μήκος {0} (τελευταία χεριά)', U),
    swimTF_('Μέση ταχύτητα τελευταίων 5{0} (m/s)', U)]);
  var fr = cur + 2;
  var rL15 = rowOf[dist - 15], rL5 = rowOf[dist - 5];
  if (rowOf[dist] !== undefined && rL15 !== undefined) g.set(fr, 1, '=IF(OR(B' + rN + '="",B' + rL15 + '=""),"",B' + rN + '-B' + rL15 + ')', swimF_(SWIM_FMT.time, 'formula'));
  else g.set(fr, 1, '', swimF_(null, 'formula'));
  if (rowOf[dist] !== undefined && rL5 !== undefined) {
    g.set(fr, 2, '=IF(OR(B' + rN + '="",B' + rL5 + '=""),"",B' + rN + '-B' + rL5 + ')', swimF_(SWIM_FMT.time, 'formula'));
    if (rL5 === rN - 1) g.set(fr, 3, '=IF(H' + rN + '="","",H' + rN + ')', swimF_(SWIM_FMT.strokes, 'formula'));
    else g.set(fr, 3, '', swimF_(null, 'formula'));
  } else {
    g.set(fr, 2, '', swimF_(null, 'formula'));
    g.set(fr, 3, '', swimF_(null, 'formula'));
  }
  g.set(fr, 4, '', swimF_(SWIM_FMT.time, 'auto'));
  g.set(fr, 5, '', swimF_(SWIM_FMT.vel, 'input'));
  g.set(fr, 6, '=IF(OR(B' + fr + '="",B' + fr + '=0),"",5' + K + '/B' + fr + ')', swimF_(SWIM_FMT.vel, 'formula'));
  g.box(cur + 1, 1, fr, 6);
  L.layout.inputs.finish = { r: fr };
  L.finishRow = fr;
  swimKeepEnd_(L, 'finish', fr);
  L.cur = fr + 2;
}

function swimLayoutFree_(L) {
  var g = L.g, rows = L.rows, T0 = L.T0, cur = L.cur;
  var freeRows = [];
  rows.forEach(function (row, i) { if (row.isFree && i > 0) freeRows.push(T0 + i); });
  L.free = null;
  if (!freeRows.length) return;
  cur = swimKeep_(L, cur, 'free');
  g.section(cur, swimT_('Ειδικοί τομείς (καθαρή κολύμβηση)'), L.LAST);
  g.headers(cur + 1, [swimT_('Τμήμα'), swimT_('Χρόνος (s)'), swimT_('Ταχύτητα (m/s)'), swimT_('Μεταβολή ταχύτητας (m/s)'),
    swimT_('Ποσοστό του συνολικού χρόνου'), swimT_('Χεριές'), 'StrRate (Cycles/min)', 'DPS (m/stroke)']);
  freeRows.forEach(function (tr, idx) {
    var x = cur + 2 + idx;
    var row = rows[tr - T0];
    g.set(x, 1, row.prevD + '-' + row.d, swimF_('@', 'label'));
    g.set(x, 2, '=IF(K' + tr + '="","",K' + tr + ')', swimF_(SWIM_FMT.time, 'formula'));
    g.set(x, 3, '=IF(C' + tr + '="","",C' + tr + ')', swimF_(SWIM_FMT.vel, 'formula'));
    g.set(x, 4, '=IF(OR(C' + tr + '="",C' + (tr - 1) + '=""),"",C' + tr + '-C' + (tr - 1) + ')', swimF_('0.00;-0.00', 'formula'));
    g.set(x, 5, '=IF(OR(K' + tr + '="",' + L.FT + '=""),"",K' + tr + '/' + L.FT + ')', swimF_(SWIM_FMT.pct, 'formula'));
    g.set(x, 6, '=IF(H' + tr + '="","",H' + tr + ')', swimF_(SWIM_FMT.strokes, 'formula'));
    g.set(x, 7, '=IF(I' + tr + '="","",I' + tr + ')', swimF_(SWIM_FMT.sr, 'formula'));
    g.set(x, 8, '=IF(J' + tr + '="","",J' + tr + ')', swimF_(SWIM_FMT.dps, 'formula'));
  });
  var freeLast = cur + 1 + freeRows.length;
  g.box(cur + 1, 1, freeLast, 8);
  L.free = { first: cur + 2, last: freeLast };
  L.layout.free = L.free;
  swimKeepEnd_(L, 'free', freeLast, cur + 4);
  L.cur = freeLast + 2;
}

function swimLayoutComposition_(L) {
  var g = L.g, race = L.race, rowOf = L.rowOf, U = L.U, cur = L.cur;
  cur = swimKeep_(L, cur, 'composition');
  g.section(cur, swimT_('Σύνθεση αγώνα (ποσοστό του συνολικού χρόνου)'), L.LAST);
  g.headers(cur + 1, [swimT_('Φάση'), swimT_('Χρόνος (s)'), swimT_('Ποσοστό')]);
  g.set(cur + 1, 5, swimMark15Text_(race, swimTF_('Εκκίνηση: 0-15{0} · Στροφές: -5/+15{0} · Τερματισμός: τελευταία 5{0}', U)), { italic: true, color: '#555555', size: 9 });
  g.merge(cur + 1, 5, cur + 1, L.LAST);
  var c1 = cur + 2;
  var r15first = rowOf[15];
  g.set(c1, 1, swimT_('Εκκίνηση'), swimF_(null, 'label'));
  g.set(c1, 2, r15first !== undefined ? '=IF(B' + r15first + '="","",B' + r15first + ')' : '', swimF_(SWIM_FMT.time, 'formula'));
  g.set(c1 + 1, 1, swimT_('Στροφές'), swimF_(null, 'label'));
  var turnsRange = L.turnFirst !== null ? swimTurnColL_('inOut') + L.turnFirst + ':' + swimTurnColL_('inOut') + L.turnLast : null;
  // 2.15.0 (SWIM_STRICT_VALUES): οι στροφές μόνο όταν μετρήθηκαν όλες, και η κολύμβηση μόνο όταν υπάρχουν όλα τα μέρη (αλλιώς
  // «τελικός − ό,τι υπάρχει» έβγαζε την κολύμβηση μεγαλύτερη).
  g.set(c1 + 1, 2, turnsRange ? '=IF(COUNT(' + turnsRange + ')' + (SWIM_STRICT_VALUES ? '<ROWS(' + turnsRange + ')' : '=0') + ',"",SUM(' + turnsRange + '))' : '', swimF_(SWIM_FMT.time, 'formula'));
  g.set(c1 + 2, 1, swimT_('Τερματισμός'), swimF_(null, 'label'));
  g.set(c1 + 2, 2, '=IF(B' + L.finishRow + '="","",B' + L.finishRow + ')', swimF_(SWIM_FMT.time, 'formula'));
  g.set(c1 + 3, 1, swimT_('Κολύμβηση'), swimF_(null, 'label'));
  var swimCond = SWIM_STRICT_VALUES
    ? 'OR(' + L.FT + '="",B' + c1 + '="",B' + (c1 + 2) + '=""' + (turnsRange ? ',B' + (c1 + 1) + '=""' : '') + ')'
    : L.FT + '=""';
  g.set(c1 + 3, 2, '=IF(' + swimCond + ',"",' + L.FT + '-SUM(B' + c1 + ':B' + (c1 + 2) + '))', swimF_(SWIM_FMT.time, 'formula'));
  for (var ci = 0; ci < 4; ci++) {
    g.set(c1 + ci, 3, '=IF(OR(B' + (c1 + ci) + '="",' + L.FT + '=""),"",B' + (c1 + ci) + '/' + L.FT + ')', swimF_(SWIM_FMT.pct, 'formula'));
  }
  g.box(cur + 1, 1, c1 + 3, 3);
  L.c1 = c1;
  L.layout.composition = { first: c1, last: c1 + 3 };

  // Σημειώσεις δίπλα στη σύνθεση
  var notes = [
    swimMark15Text_(race, swimTF_('ΔΑΚ = (Χεριές + Χρόνος από τα 15{0} έως τον τοίχο) / (μέτρα / 10), για κάθε μήκος: σε πισίνα 50μ. /3,5 όπως στο Excel, σε πισίνα 25 /1,0 ανά μήκος.', U)) +
      (L.yards ? swimT_(' Σε γιάρδες και «ανά 10yd».') : ''),
    swimMark15Text_(race, swimTF_('StrRate, DPS, SL μόνο στην καθαρή κολύμβηση (15{0} μετά τον τοίχο έως 5{0} πριν τον επόμενο). DPS: μέτρα ανά χεριά (ελ./υπτ. ανά χέρι) · SL: μέτρα ανά κύκλο = ταχύτητα × 60 ÷ StrRate.', U)),
    swimTF_('Πορτοκαλί ταχύτητα: τμήμα εκκίνησης / στροφής / τελευταίων 5{0} – συμβατική (στον τοίχο μετράει η επαφή, όχι το κεφάλι). Σύγκρινε εκεί τους χρόνους.', U),
    swimT_('Χρόνος στροφής: ανάποδη (ελεύθερο/ύπτιο) από την τελευταία είσοδο χεριού έως την αποκόλληση · ανοιχτή (πεταλούδα, πρόσθιο, αλλαγή στυλ) από την επαφή στον τοίχο · σκυταλοδρομία: χρόνος αλλαγής.'),
    swimT_('StrRate: από τους χρόνους των χεριών (60 ÷ χρόνος κύκλου, όπως η συχνότητα του βίντεο) όπου συμφωνούν με τις χεριές του τμήματος, αλλιώς χεριές ÷ χρόνο · Λευκά: πληκτρολόγηση · Γαλάζια: αυτόματα από το Kinovea · Γκρι: τύποι.') +
      (L.yards ? swimT_(' Ταχύτητες σε m/s (1yd = 0,9144μ.), με τις τιμές σε yd/s στις τελευταίες στήλες.') : '') +
      // (2.36.0) Γιάρδες με mark15: το «15» στο σημάδι των 15 μ. και η συχνότητα από όλους τους κύκλους του μήκους.
      (swimYdMark_(race) ? swimT_(' Το «15» είναι το σημάδι των 15μ. (16.4yd)· η StrRate από όλους τους κύκλους κάθε μήκους.') : '')
  ];
  notes.forEach(function (t, i) {
    g.set(c1 + i, 5, t, { italic: true, color: '#555555', size: 9, wrap: true });
    g.merge(c1 + i, 5, c1 + i, L.LAST);
    g.rowHeights[c1 + i] = 30;
  });
  swimKeepEnd_(L, 'composition', c1 + notes.length - 1);
  L.cur = c1 + notes.length + 1;
}

/** Τιμή ή κενό για στατικά κελιά σύγκρισης. */
function swimV_(v, digits) {
  return v === null || v === undefined || !isFinite(v) ? '' : swimFixed_(v, digits === undefined ? 3 : digits);
}

/** Γραμμή της ανάλυσης σύγκρισης στο ίδιο σημείο ελέγχου. */
function swimRowAt_(analysis, d) {
  if (!analysis) return null;
  for (var i = 0; i < analysis.rows.length; i++) if (Math.abs(analysis.rows[i].d - d) < 1e-9) return analysis.rows[i];
  return null;
}

function swimBlockAt_(analysis, to) {
  if (!analysis) return null;
  for (var i = 0; i < analysis.blocks.length; i++) if (analysis.blocks[i].to === to) return analysis.blocks[i];
  return null;
}

function swimTurnAt_(analysis, wall) {
  if (!analysis) return null;
  for (var i = 0; i < analysis.turns.length; i++) if (analysis.turns[i].wall === wall) return analysis.turns[i];
  return null;
}

/** Μεταβολή της ταχύτητας από το προηγούμενο τμήμα (ίδια ανάλυση). */
function swimVelChange_(analysis, d) {
  if (!analysis) return null;
  for (var i = 1; i < analysis.rows.length; i++) {
    if (Math.abs(analysis.rows[i].d - d) < 1e-9) {
      var a = analysis.rows[i - 1].vel, b = analysis.rows[i].vel;
      return a !== null && b !== null ? b - a : null;
    }
  }
  return null;
}

/**
 * Συγκριτική αναφορά (όπως στο Excel): PB του αθλητή, αγώνας, elite. Οι τιμές του αγώνα είναι τύποι προς τους
 * πίνακες του φύλλου, του PB και της αναφοράς στατικές (ξαναγράφονται όταν αλλάζει η επιλογή).
 */
function swimLayoutCompare_(L) {
  var g = L.g, race = L.race, rows = L.rows, T0 = L.T0, U = L.U, x = L.extras;
  var pbA = x.pb ? x.pb.analysis : null, elA = x.elite ? x.elite.analysis : null;
  var pbRace = x.pb ? x.pb.race : null;
  var cur = swimKeep_(L, L.cur, 'compare');
  var cmp = { first: null };
  L.cmp = cmp;

  g.section(cur, swimT_('Συγκριτική αναφορά: PB – αγώνας – elite'), L.LAST);
  // Η ετικέτα του PB με τη φάση του αγώνα στη γλώσσα του report (η x.pb.label μένει όπως τη δίνει η swimRaceLabel_).
  var pbLabel = x.pb ? (x.pb.race ? 'PB: ' + swimRaceLabel_(x.pb.race, x.pb.analysis, true) : x.pb.label) : swimT_('PB: (δεν επιλέχθηκε)');
  var legend = [pbLabel, x.elite ? 'Elite: ' + x.elite.label : swimT_('Elite: (δεν επιλέχθηκε)')].join('   ·   ');
  g.set(cur + 1, 1, legend, { italic: true, color: SWIM_COLORS.dim, size: 9, wrap: true });
  g.merge(cur + 1, 1, cur + 1, L.LAST);
  cur += 2;

  // (2.36.0) Στις γιάρδες με mark15 το «15» των τίτλων ως το σημάδι των 15 μ. (16.4yd), μετά τη μετάφραση.
  var hdr = function (labels) { g.headers(cur, labels.map(function (h) { return swimMark15Text_(race, swimT_(h)); })); cur++; };
  var cell = function (r, c, v, fmt, kind) { g.set(r, c, v, swimF_(fmt, kind || 'formula')); };
  // 2.15.0: οι τιμές ενός τμήματος (χρόνος, ταχύτητα, χεριές, συχνότητα) του PB / της αναφοράς μόνο για το ίδιο τμήμα: μια αναφορά με
  // χρόνους μόνο ανά 50 έχει στα 50 το 0–50, όχι το 45–50 του αγώνα. Οι χρόνοι στα σημεία (αθροιστικοί) συγκρίνονται πάντα.
  var same = function (a, row) {
    var x = swimRowAt_(a, row.d);
    return x && Math.abs(x.prevD - row.prevD) < 1e-9 ? x : null;
  };
  var change = function (a, i) {
    var x = i > 0 ? same(a, rows[i]) : null, y = i > 0 ? same(a, rows[i - 1]) : null;
    return x && y && x.vel !== null && y.vel !== null ? x.vel - y.vel : null;
  };
  var colors = function (r, cols, bg) { cols.forEach(function (c) { var o = g.get(r, c); if (o) o.bg = bg; }); };

  // 1) Περάσματα και ταχύτητα ανά τμήμα
  g.set(cur, 1, swimT_('Περάσματα και ταχύτητα ανά τμήμα'), { bold: true, color: SWIM_COLORS.title, size: 10 });
  g.merge(cur, 1, cur, L.LAST);
  cur++;
  hdr([swimTF_('Απόσταση ({0})', U), 'Χρόνος PB', 'Χρόνος', 'Χρόνος elite', 'Δ από PB (s)', 'Δ από elite (s)',
    'Ταχ. PB (m/s)', 'Ταχ. (m/s)', 'Ταχ. elite (m/s)', 'Χρόνος τμήματος PB', 'Χρόνος τμήματος', 'Χρόνος τμήματος elite',
    'Μεταβολή ταχ. PB', 'Μεταβολή ταχ.', 'Μεταβολή ταχ. elite']);
  cmp.passFirst = cur;
  rows.forEach(function (row, i) {
    var r = cur + i, tr = T0 + i;
    var pr = swimRowAt_(pbA, row.d), er = swimRowAt_(elA, row.d);
    var ps = same(pbA, row), es = same(elA, row);
    // (2.36.0) Γιάρδες με mark15: το «15» στη θέση του (16.4).
    var pos = swimPos_(race, row.d);
    g.set(r, 1, pos, swimF_(pos !== row.d ? '0.0' : null, 'label'));
    cell(r, 2, pr ? swimV_(pr.t) : '', SWIM_FMT.time, 'auto');
    cell(r, 3, '=IF(B' + tr + '="","",B' + tr + ')', SWIM_FMT.time);
    cell(r, 4, er ? swimV_(er.t) : '', SWIM_FMT.time, 'auto');
    cell(r, 5, '=IF(OR(C' + r + '="",B' + r + '=""),"",C' + r + '-B' + r + ')', '+0.00;-0.00;0.00');
    cell(r, 6, '=IF(OR(C' + r + '="",D' + r + '=""),"",C' + r + '-D' + r + ')', '+0.00;-0.00;0.00');
    cell(r, 7, ps ? swimV_(ps.vel) : '', SWIM_FMT.vel, 'auto');
    cell(r, 8, '=IF(C' + tr + '="","",C' + tr + ')', SWIM_FMT.vel);
    cell(r, 9, es ? swimV_(es.vel) : '', SWIM_FMT.vel, 'auto');
    cell(r, 10, ps ? swimV_(ps.segTime) : '', SWIM_FMT.time, 'auto');
    cell(r, 11, '=IF(K' + tr + '="","",K' + tr + ')', SWIM_FMT.time);
    cell(r, 12, es ? swimV_(es.segTime) : '', SWIM_FMT.time, 'auto');
    cell(r, 13, swimV_(change(pbA, i)), '+0.00;-0.00;0.00', 'auto');
    cell(r, 14, i > 0 ? '=IF(OR(C' + tr + '="",C' + (tr - 1) + '=""),"",C' + tr + '-C' + (tr - 1) + ')' : '', '+0.00;-0.00;0.00');
    cell(r, 15, swimV_(change(elA, i)), '+0.00;-0.00;0.00', 'auto');
    if (!row.isFree) colors(r, [7, 8, 9], SWIM_COLORS.phase);
  });
  cmp.passLast = cur + rows.length - 1;
  g.box(cmp.passFirst - 1, 1, cmp.passLast, 15);
  swimKeepEnd_(L, 'compare', cmp.passLast, cmp.passFirst + 2);
  cur = cmp.passLast + 2;

  // 2) Συχνότητα, μήκος χεριάς, κύκλου και χεριές (καθαρή κολύμβηση)
  cur = swimKeep_(L, cur, 'compareTable');
  g.set(cur, 1, swimT_('Συχνότητα και μήκος χεριάς (καθαρή κολύμβηση)'), { bold: true, color: SWIM_COLORS.title, size: 10 });
  g.merge(cur, 1, cur, L.LAST);
  cur++;
  hdr([swimTF_('Απόσταση ({0})', U), 'SR PB', 'SR', 'SR elite', 'DPS PB', 'DPS', 'DPS elite', 'SL PB', 'SL', 'SL elite', 'Χεριές PB', 'Χεριές', 'Χεριές elite']);
  cmp.strokeFirst = cur;
  rows.forEach(function (row, i) {
    var r = cur + i, tr = T0 + i;
    var pr = same(pbA, row), er = same(elA, row);
    var pos = swimPos_(race, row.d);
    g.set(r, 1, pos, swimF_(pos !== row.d ? '0.0' : null, 'label'));
    cell(r, 2, pr ? swimV_(pr.sr) : '', SWIM_FMT.sr, 'auto');
    cell(r, 3, '=IF(I' + tr + '="","",I' + tr + ')', SWIM_FMT.sr);
    cell(r, 4, er ? swimV_(er.sr) : '', SWIM_FMT.sr, 'auto');
    cell(r, 5, pr ? swimV_(pr.dps) : '', SWIM_FMT.dps, 'auto');
    cell(r, 6, '=IF(J' + tr + '="","",J' + tr + ')', SWIM_FMT.dps);
    cell(r, 7, er ? swimV_(er.dps) : '', SWIM_FMT.dps, 'auto');
    cell(r, 8, pr ? swimV_(pr.sl) : '', SWIM_FMT.dps, 'auto');
    cell(r, 9, '=IF(M' + tr + '="","",M' + tr + ')', SWIM_FMT.dps);
    cell(r, 10, er ? swimV_(er.sl) : '', SWIM_FMT.dps, 'auto');
    cell(r, 11, pr ? swimV_(pr.strokes, 2) : '', SWIM_FMT.strokes, 'auto');
    cell(r, 12, '=IF(H' + tr + '="","",H' + tr + ')', SWIM_FMT.strokes);
    cell(r, 13, er ? swimV_(er.strokes, 2) : '', SWIM_FMT.strokes, 'auto');
  });
  cmp.strokeLast = cur + rows.length - 1;
  g.box(cmp.strokeFirst - 1, 1, cmp.strokeLast, 13);
  swimKeepEnd_(L, 'compareTable', cmp.strokeLast, cmp.strokeFirst + 2);
  cur = cmp.strokeLast + 2;

  // 3) Ανά 50
  var blocks = L.analysis.blocks;
  if (blocks.length && L.p50First !== null) {
    cur = swimKeep_(L, cur, 'compareTable');
    g.set(cur, 1, swimTF_('Ανά 50{0}: χρόνος, ΔΑΚ, Swolf, συχνότητα', U), { bold: true, color: SWIM_COLORS.title, size: 10 });
    g.merge(cur, 1, cur, L.LAST);
    cur++;
    hdr(['50' + U, 'Χρόνος PB', 'Χρόνος', 'Χρόνος elite', 'ΔΑΚ PB', 'ΔΑΚ', 'ΔΑΚ elite', 'Swolf PB', 'Swolf', 'Swolf elite', 'SR PB', 'SR', 'SR elite']);
    cmp.p50First = cur;
    // 2.15.0: η συχνότητα και ο ΔΑΚ των αγώνων της βιβλιοθήκης με χεριές ανά 50 (παλιό Excel 400–1500) είναι όλου του 50άρι, με τις
    // στροφές: δεν συγκρίνονται με της καθαρής κολύμβησης (κενά).
    var whole = function (rc) { return !!(rc && rc.strokesPer50); };
    var pbWhole = whole(pbRace), elWhole = whole(x.elite ? x.elite.race : null);
    blocks.forEach(function (b, i) {
      var r = cur + i, pr = L.per50Rows[b.to];
      var pb = swimBlockAt_(pbA, b.to), el = swimBlockAt_(elA, b.to);
      g.set(r, 1, b.from + '-' + b.to, swimF_('@', 'label'));
      cell(r, 2, pb ? swimV_(pb.time) : '', SWIM_FMT.time, 'auto');
      cell(r, 3, pr ? '=IF(B' + pr + '="","",B' + pr + ')' : '', SWIM_FMT.time);
      cell(r, 4, el ? swimV_(el.time) : '', SWIM_FMT.time, 'auto');
      cell(r, 5, pb && !pbWhole ? swimV_(pb.dak) : '', SWIM_FMT.vel, 'auto');
      cell(r, 6, pr ? '=IF(H' + pr + '="","",H' + pr + ')' : '', SWIM_FMT.vel);
      cell(r, 7, el && !elWhole ? swimV_(el.dak) : '', SWIM_FMT.vel, 'auto');
      cell(r, 8, pb ? swimV_(pb.swolf) : '', SWIM_FMT.time, 'auto');
      cell(r, 9, pr ? '=IF(G' + pr + '="","",G' + pr + ')' : '', SWIM_FMT.time);
      cell(r, 10, el ? swimV_(el.swolf) : '', SWIM_FMT.time, 'auto');
      cell(r, 11, pb && !pbWhole ? swimV_(pb.sr) : '', SWIM_FMT.sr, 'auto');
      cell(r, 12, pr ? '=IF(E' + pr + '="","",E' + pr + ')' : '', SWIM_FMT.sr);
      cell(r, 13, el && !elWhole ? swimV_(el.sr) : '', SWIM_FMT.sr, 'auto');
      [5, 6, 7].forEach(function (c) { var o = g.get(r, c); o.bold = true; o.color = SWIM_COLORS.dakText; });
    });
    cmp.p50Last = cur + blocks.length - 1;
    g.box(cmp.p50First - 1, 1, cmp.p50Last, 13);
    swimKeepEnd_(L, 'compareTable', cmp.p50Last, cmp.p50First + 2);
    cur = cmp.p50Last + 2;
  }

  // 4) Στροφές
  var turns = L.analysis.turns;
  if (turns.length && L.turnFirst !== null) {
    cur = swimKeep_(L, cur, 'compareTable');
    g.set(cur, 1, swimT_('Στροφές'), { bold: true, color: SWIM_COLORS.title, size: 10 });
    g.merge(cur, 1, cur, L.LAST);
    cur++;
    hdr([swimTF_('Τοίχος ({0})', U), '-5/+15 PB', '-5/+15', '-5/+15 elite', 'Τοίχος→+15 PB', 'Τοίχος→+15', 'Τοίχος→+15 elite',
      'Χρόνος στροφής PB', 'Χρόνος στροφής', 'Υποβρύχια PB', 'Υποβρύχια', 'Δελφινισμοί PB', 'Δελφινισμοί']);
    cmp.turnFirst = cur;
    turns.forEach(function (t, i) {
      var r = cur + i, tr = L.turnRows[t.wall];
      var pt = swimTurnAt_(pbA, t.wall), et = swimTurnAt_(elA, t.wall);
      g.set(r, 1, t.wall, swimF_(null, 'label'));
      cell(r, 2, pt ? swimV_(pt.inOut) : '', SWIM_FMT.time, 'auto');
      var tc = function (key) { return swimTurnColL_(key) + tr; };
      cell(r, 3, '=IF(' + tc('inOut') + '="","",' + tc('inOut') + ')', SWIM_FMT.time);
      cell(r, 4, et ? swimV_(et.inOut) : '', SWIM_FMT.time, 'auto');
      cell(r, 5, pt ? swimV_(pt.out15) : '', SWIM_FMT.time, 'auto');
      cell(r, 6, '=IF(' + tc('out15') + '="","",' + tc('out15') + ')', SWIM_FMT.time);
      cell(r, 7, et ? swimV_(et.out15) : '', SWIM_FMT.time, 'auto');
      cell(r, 8, pt ? swimV_(swimManualTurn_(pbRace, t.wall, 'turnTime', pt.turnTime)) : '', SWIM_FMT.time, 'auto');
      cell(r, 9, '=IF(' + tc('turnTime') + '="","",' + tc('turnTime') + ')', SWIM_FMT.time);
      cell(r, 10, pt ? swimV_(pt.underwaterTime) : '', SWIM_FMT.time, 'auto');
      cell(r, 11, '=IF(' + tc('uwTime') + '="","",' + tc('uwTime') + ')', SWIM_FMT.time);
      cell(r, 12, pt && pt.kicks !== null ? pt.kicks : '', SWIM_FMT.int, 'auto');
      cell(r, 13, '=IF(' + tc('kicks') + '="","",' + tc('kicks') + ')', SWIM_FMT.int);
    });
    cmp.turnLast = cur + turns.length - 1;
    g.box(cmp.turnFirst - 1, 1, cmp.turnLast, 13);
    swimKeepEnd_(L, 'compareTable', cmp.turnLast, cmp.turnFirst + 2);
    cur = cmp.turnLast + 2;
  }

  // 5) Εκκίνηση, φάσεις και τερματισμός: μία γραμμή για καθένα
  cur = swimKeep_(L, cur, 'compareTable');
  g.set(cur, 1, swimT_('Εκκίνηση, φάσεις και τελικός χρόνος'), { bold: true, color: SWIM_COLORS.title, size: 10 });
  g.merge(cur, 1, cur, L.LAST);
  cur++;
  // 2.27.0: η είσοδος του κεφαλιού (Kinovea 2.41.0)· του ΑΡ και του elite μόνο με το ίδιο είδος εισόδου με τον αγώνα.
  var head = swimEntryHead_(race);
  hdr(['', 'Αντίδραση (s)', 'Βατήρας (s)', head ? 'Είσοδος κεφαλιού (s)' : 'Είσοδος (s)', 'Πτήση (s)', 'Έξοδος (s)', 'Δελφινισμοί', swimTF_('Εκκίνηση 0-15{0} (s)', U),
    'Στροφές -5/+15 (s)', swimTF_('Τελευταία 5{0} (s)', U), 'Κολύμβηση (s)', 'Τελικός χρόνος (s)']);
  cmp.phaseFirst = cur;
  var sv = L.startValues;
  var phaseRow = function (r, label, a, rr, isRace) {
    g.set(r, 1, label, swimF_(null, 'label'));
    if (isRace) {
      // 2.21.0: οι στήλες της εκκίνησης με τη σειρά των γεγονότων (L.startCol).
      var sc = function (key) { return swimColLetter_(L.startCol[key]) + sv; };
      cell(r, 2, '=IF(' + sc('reaction') + '="","",' + sc('reaction') + ')', SWIM_FMT.time);
      cell(r, 3, '=IF(' + sc('blockTime') + '="","",' + sc('blockTime') + ')', SWIM_FMT.time);
      cell(r, 4, '=IF(' + sc('entryTime') + '="","",' + sc('entryTime') + ')', SWIM_FMT.time);
      cell(r, 5, '=IF(' + sc('flightTime') + '="","",' + sc('flightTime') + ')', SWIM_FMT.time);
      cell(r, 6, '=IF(' + sc('underwaterTime') + '="","",' + sc('underwaterTime') + ')', SWIM_FMT.time);
      cell(r, 7, '=IF(' + sc('kicks') + '="","",' + sc('kicks') + ')', SWIM_FMT.int);
      cell(r, 8, '=IF(B' + L.c1 + '="","",B' + L.c1 + ')', SWIM_FMT.time);
      cell(r, 9, '=IF(B' + (L.c1 + 1) + '="","",B' + (L.c1 + 1) + ')', SWIM_FMT.time);
      cell(r, 10, '=IF(B' + (L.c1 + 2) + '="","",B' + (L.c1 + 2) + ')', SWIM_FMT.time);
      cell(r, 11, '=IF(B' + (L.c1 + 3) + '="","",B' + (L.c1 + 3) + ')', SWIM_FMT.time);
      cell(r, 12, '=IF(' + L.FT + '="","",' + L.FT + ')', SWIM_FMT.time);
      return;
    }
    var m = rr && rr.manual ? rr.manual : {};
    var st = a ? a.start : {};
    var pick = function (manual, auto) { var v = swimNum_(manual); return v !== null ? v : auto; };
    cell(r, 2, swimV_(swimNum_(m.reaction)), SWIM_FMT.time, 'auto');
    cell(r, 3, swimV_(pick(m.blockTime, st.blockTime)), SWIM_FMT.time, 'auto');
    var sameEntry = swimEntryHead_(rr) === head;
    cell(r, 4, sameEntry ? swimV_(pick(m.entryTime, st.entryTime)) : '', SWIM_FMT.time, 'auto');
    cell(r, 5, sameEntry ? swimV_(st.flightTime) : '', SWIM_FMT.time, 'auto');
    cell(r, 6, swimV_(pick(m.underwaterTime, st.underwaterTime)), SWIM_FMT.time, 'auto');
    cell(r, 7, st.kicks !== null && st.kicks !== undefined ? st.kicks : '', SWIM_FMT.int, 'auto');
    var s = a ? a.summary : {};
    cell(r, 8, swimV_(s.startTime), SWIM_FMT.time, 'auto');
    cell(r, 9, swimV_(s.turnsTime), SWIM_FMT.time, 'auto');
    cell(r, 10, swimV_(s.finishTime), SWIM_FMT.time, 'auto');
    var turnsMissing = SWIM_STRICT_VALUES && a && a.turns && a.turns.length && (s.turnsTime === null || s.turnsTime === undefined);
    var swim = s.finalTime && s.startTime !== null && s.finishTime !== null && !turnsMissing ? s.finalTime - s.startTime - (s.turnsTime || 0) - s.finishTime : null;
    cell(r, 11, swimV_(swim), SWIM_FMT.time, 'auto');
    cell(r, 12, swimV_(s.finalTime), SWIM_FMT.time, 'auto');
  };
  phaseRow(cur, 'PB', pbA, pbRace, false);
  phaseRow(cur + 1, swimT_('Αγώνας'), null, null, true);
  phaseRow(cur + 2, 'Elite', elA, x.elite ? x.elite.race : null, false);
  cmp.phaseLast = cur + 2;
  g.box(cmp.phaseFirst - 1, 1, cmp.phaseLast, 12);
  swimKeepEnd_(L, 'compareTable', cmp.phaseLast);
  L.cur = cmp.phaseLast + 2;
  L.layout.compare = cmp;
}

/** Χειροκίνητος χρόνος στροφής (αν γράφτηκε στο πάνελ) ή ο αυτόματος. */
function swimManualTurn_(race, wall, key, auto) {
  var m = race && race.manual && race.manual.turns ? race.manual.turns[String(wall)] : null;
  var v = m ? swimNum_(m[key]) : null;
  return v !== null ? v : auto;
}

/** Πίνακες επιπέδων 2015–2024: εκκίνηση 0-15, στροφή τοίχος → +15 και στροφές μικτής. */
function swimLayoutBenchmarks_(L) {
  var g = L.g, b = L.extras.benchmarks, U = L.U, cur = L.cur;
  var levels = b.levels.map(swimT_);
  var bench = { rows: [] };
  L.bench = bench;
  cur = swimKeep_(L, cur, 'bench');
  g.section(cur, swimT_('Επίπεδα (Δεδομένα 2015–2024)'), L.LAST);
  cur++;
  g.headers(cur, [swimT_('Δείκτης')].concat(levels).concat([swimT_('Αθλητής'), swimT_('Επίπεδο αθλητή')]));
  var hdrRow = cur;
  cur++;
  var levelFormula = function (r) {
    // Το καλύτερο επίπεδο που φτάνει ο αθλητής (μικρότερος χρόνος = καλύτερο).
    var expr = '"' + swimTF_('κάτω από {0}', levels[levels.length - 1]) + '"';
    for (var i = levels.length - 1; i >= 0; i--) {
      var c = swimColLetter_(2 + i);
      expr = 'IF(AND(' + c + r + '<>"",H' + r + '<=' + c + r + '),"' + levels[i] + '",' + expr + ')';
    }
    return '=IF(H' + r + '="","",' + expr + ')';
  };
  var addRow = function (label, values, athleteFormula) {
    var r = cur;
    g.set(r, 1, label, swimF_(null, 'label'));
    for (var i = 0; i < levels.length; i++) g.set(r, 2 + i, values[i] === null || values[i] === undefined ? '' : values[i], swimF_(SWIM_FMT.time, 'auto'));
    g.set(r, 8, athleteFormula, { fmt: SWIM_FMT.time, bg: SWIM_COLORS.kpiDak, bold: true, color: SWIM_COLORS.dakText, align: 'center' });
    g.set(r, 9, levelFormula(r), { bg: SWIM_COLORS.label, bold: true, align: 'center', color: SWIM_COLORS.title });
    g.merge(r, 9, r, 10);
    bench.rows.push({ r: r, label: label });
    cur++;
    return r;
  };
  if (b.start) {
    var r15 = L.rowOf[15];
    bench.start = addRow(swimMark15Text_(L.race, swimTF_('Εκκίνηση 0-15{0}', U)), b.start.values, r15 !== undefined ? '=IF(B' + r15 + '="","",B' + r15 + ')' : '');
  }
  if (b.turn && L.turnFirst !== null) {
    bench.turn = addRow(swimMark15Text_(L.race, swimTF_('Στροφή → +15{0} (μ.ό.)', U)), b.turn.values,
      '=IFERROR(AVERAGE(' + swimTurnColL_('out15') + L.turnFirst + ':' + swimTurnColL_('out15') + L.turnLast + '),"")');
    bench.turnBest = addRow(swimMark15Text_(L.race, swimTF_('Στροφή → +15{0} (καλύτερη)', U)), b.turn.values,
      '=IF(COUNT(' + swimTurnColL_('out15') + L.turnFirst + ':' + swimTurnColL_('out15') + L.turnLast + ')=0,"",MIN(' +
      swimTurnColL_('out15') + L.turnFirst + ':' + swimTurnColL_('out15') + L.turnLast + '))');
  }
  bench.im = [];
  if (b.im && b.im.length && L.turnFirst !== null) {
    L.analysis.turns.forEach(function (t) {
      var match = b.im.filter(function (x) { return x.from === t.styleIn && x.to === t.styleOut; })[0];
      if (!match) return;
      var tr = L.turnRows[t.wall];
      var r = addRow(swimTF_('Στροφή {0}: {1} → {2}', t.wall + U, swimStyleName_(t.styleIn), swimStyleName_(t.styleOut)), match.values,
        '=IF(' + swimTurnColL_('out15') + tr + '="","",' + swimTurnColL_('out15') + tr + ')');
      bench.im.push(r);
    });
  }
  g.box(hdrRow, 1, cur - 1, 10);

  // Βοηθητικός πίνακας για τα γραφήματα: επίπεδα και αθλητής σε ξεχωριστές σειρές (ο αθλητής με άλλο χρώμα).
  if (bench.start || bench.turn) {
    var h0 = cur + 1;
    g.set(h0, 1, swimT_('Για τα γραφήματα'), { italic: true, color: SWIM_COLORS.dim, size: 9 });
    g.headers(h0 + 1, [swimT_('Επίπεδο'), swimT_('Εκκίνηση: επίπεδα'), swimT_('Εκκίνηση: αθλητής'), swimT_('Στροφή: επίπεδα'), swimT_('Στροφή: αθλητής')]);
    var names = levels.concat([swimT_('Αθλητής')]);
    names.forEach(function (name, i) {
      var r = h0 + 2 + i, isAthlete = i === levels.length;
      var col = swimColLetter_(2 + i);
      g.set(r, 1, name, swimF_('@', 'label'));
      var pair = function (srcRow, c) {
        if (!srcRow) { g.set(r, c, '', swimF_(null, 'formula')); g.set(r, c + 1, '', swimF_(null, 'formula')); return; }
        g.set(r, c, isAthlete ? '' : '=IF(' + col + srcRow + '="","",' + col + srcRow + ')', swimF_(SWIM_FMT.time, 'formula'));
        g.set(r, c + 1, isAthlete ? '=IF(H' + srcRow + '="","",H' + srcRow + ')' : '', swimF_(SWIM_FMT.time, 'formula'));
      };
      pair(bench.start, 2);
      pair(bench.turn, 4);
    });
    bench.helper = { first: h0 + 2, last: h0 + 2 + levels.length };
    g.box(h0 + 1, 1, bench.helper.last, 5);
    cur = bench.helper.last + 1;
  }
  swimKeepEnd_(L, 'bench', bench.helper ? bench.helper.last : cur - 1, hdrRow + 2);
  L.cur = cur + 1;
  L.layout.bench = bench;
}

/** Μικτή: συμμετοχή κάθε στυλ στον χρόνο · σκυταλοδρομίες: διαδρομές · τελικός: 50άρια του αθλητή και των φιναλίστ. */
function swimLayoutExtras_(L) {
  var g = L.g, race = L.race, rowOf = L.rowOf, U = L.U, cur = L.cur;
  L.extra = {};
  var legs = 4, leg = race.distance / legs;
  var legsOk = (race.style === 'im' || race.relay) && leg > 0 && Math.abs(leg - Math.round(leg)) < 1e-9;
  if (legsOk) {
    var title = swimT_(race.relay ? 'Διαδρομές της σκυταλοδρομίας' : 'Συμμετοχή των στυλ στον συνολικό χρόνο');
    cur = swimKeep_(L, cur, 'legs');
    g.section(cur, title, L.LAST);
    cur++;
    g.headers(cur, [swimT_(race.relay ? 'Διαδρομή' : 'Στυλ'), swimT_('Χρόνος (s)'), swimT_('Ποσοστό'), swimT_('Μέση ταχύτητα (m/s)')]);
    var first = cur + 1;
    for (var i = 0; i < legs; i++) {
      var r = first + i, dEnd = leg * (i + 1), dStart = leg * i;
      var re = rowOf[dEnd], rs = dStart === 0 ? null : rowOf[dStart];
      var name = race.style === 'im' ? swimStyleName_(swimStyleAt_(race, dEnd)) : swimTF_('{0}η διαδρομή', i + 1);
      if (race.relay && race.style === 'im') name = swimTF_('{0}η: {1}', i + 1, name);
      g.set(r, 1, name, swimF_('@', 'label'));
      if (re !== undefined && rs !== undefined)
        g.set(r, 2, rs === null ? '=IF(B' + re + '="","",B' + re + ')' : '=IF(OR(B' + re + '="",B' + rs + '=""),"",B' + re + '-B' + rs + ')', swimF_(SWIM_FMT.time, 'formula'));
      else g.set(r, 2, '', swimF_(SWIM_FMT.time, 'formula'));
      g.set(r, 3, '=IF(OR(B' + r + '="",' + L.FT + '=""),"",B' + r + '/' + L.FT + ')', swimF_(SWIM_FMT.pct, 'formula'));
      g.set(r, 4, '=IF(OR(B' + r + '="",B' + r + '=0),"",' + leg + L.K + '/B' + r + ')', swimF_(SWIM_FMT.vel, 'formula'));
    }
    g.box(cur, 1, first + legs - 1, 4);
    L.extra.legs = { first: first, last: first + legs - 1 };
    swimKeepEnd_(L, 'legs', first + legs - 1);
    cur = first + legs + 1;
  }

  var fin = L.extras.finalists || [];
  if (fin.length >= 2 && L.analysis.blocks.length && L.p50First !== null) {
    cur = swimKeep_(L, cur, 'finalists');
    g.section(cur, L.extras.finalsLabel
      ? swimTF_('Κατανομή ανά 50{0}: αθλητής – {1} ({2} φιναλίστ)', U, swimL_(L.extras.finalsLabel), fin.length)
      : swimTF_('Κατανομή ανά 50{0}: αθλητής – τελικός ({1} αναφορές της ίδιας πηγής)', U, fin.length), L.LAST);
    cur++;
    var cols = ['50' + U, swimT_('Αθλητής'), swimT_('Μέσος όρος τελικού'), swimT_('Καλύτερος'), swimT_('Δ από μ.ο. (s)')];
    var shown = fin.slice(0, 8);
    shown.forEach(function (f) { cols.push(f.label); });
    g.headers(cur, cols);
    var f0 = cur + 1;
    L.analysis.blocks.forEach(function (b, i) {
      var r = f0 + i, pr = L.per50Rows[b.to];
      g.set(r, 1, b.from + '-' + b.to, swimF_('@', 'label'));
      g.set(r, 2, pr ? '=IF(B' + pr + '="","",B' + pr + ')' : '', swimF_(SWIM_FMT.time, 'formula'));
      var vals = fin.map(function (f) { var x = swimBlockAt_(f.analysis, b.to); return x ? x.time : null; }).filter(function (v) { return v !== null; });
      g.set(r, 3, vals.length ? swimV_(vals.reduce(function (a, c) { return a + c; }, 0) / vals.length) : '', swimF_(SWIM_FMT.time, 'auto'));
      g.set(r, 4, vals.length ? swimV_(Math.min.apply(null, vals)) : '', swimF_(SWIM_FMT.time, 'auto'));
      g.set(r, 5, '=IF(OR(B' + r + '="",C' + r + '=""),"",B' + r + '-C' + r + ')', swimF_('+0.00;-0.00;0.00', 'formula'));
      shown.forEach(function (f, j) {
        var x = swimBlockAt_(f.analysis, b.to);
        g.set(r, 6 + j, x ? swimV_(x.time) : '', swimF_(SWIM_FMT.time, 'auto'));
      });
    });
    var fl = f0 + L.analysis.blocks.length - 1;
    g.box(cur, 1, fl, 5 + shown.length);
    L.extra.finalists = { first: f0, last: fl };
    swimKeepEnd_(L, 'finalists', fl, f0 + 2);
    cur = fl + 2;
  }
  L.cur = cur;
}

/** Ένα γραφικό του βίντεο σε όλο το πλάτος (16:9): ο αγώνας απέναντι στον τελικό. */
var SWIM_GRAPHIC = { width: 1116, height: 628 };

/**
 * Ο αγώνας απέναντι στον τελικό του αγωνίσματος (ή στην αναφορά) μετά τον τερματισμό, με τα γραφικά του βίντεο: ο πίνακας
 * του τελικού, ο πίνακας του αγώνα, το Δ σε κάθε πέρασμα και η ταχύτητα ανά τμήμα. Ολόκληρος σε μία σελίδα.
 */
function swimLayoutVersusGraphic_(L) {
  var gr = L.race.graphics;
  if (!gr || !gr.versus || L.race.training) return;
  var g = L.g;
  var cur = swimKeep_(L, L.cur, 'versus', true);
  g.section(cur, L.race.finals && L.race.finals.label ? swimT_('Ο αγώνας ανάμεσα στους φιναλίστ στο βίντεο: ') + swimL_(L.race.finals.label)
    : swimT_('Ο αγώνας απέναντι στην αναφορά στο βίντεο'), L.LAST);
  var full = swimLayoutWidth_(L.LAST);
  var top = cur + 1, rows = Math.ceil((SWIM_GRAPHIC.height + 8) / SWIM_ROW_H);
  L.layout.images.push({ fileId: gr.versus, row: top, x: Math.round((full - SWIM_GRAPHIC.width) / 2), offsetY: 4,
    width: SWIM_GRAPHIC.width, height: SWIM_GRAPHIC.height, fit: true });
  swimKeepEnd_(L, 'versus', top + rows - 1);
  L.cur = top + rows + 1;
}

/**
 * Το καρέ του τερματισμού από το Kinovea, με τα γραφικά του βίντεο (χρόνος, πέρασμα, γράφημα ταχύτητας): μεγάλη
 * εικόνα στο κέντρο, πριν από τα γραφήματα, ολόκληρη σε μία σελίδα.
 */
function swimLayoutFinalFrame_(L) {
  var ff = L.race.finalFrame;
  if (!ff || !ff.fileId) return;
  var g = L.g, W = L.LAST;
  var cur = swimKeep_(L, L.cur, 'finalFrame', true);
  var at = ff.t !== null && ff.t !== undefined && isFinite(ff.t) ? swimT_(' · καρέ στο ') + swimFormatTime_(ff.t) + ' s' : '';
  g.section(cur, swimT_('Τερματισμός στο βίντεο (Kinovea)') + at, W);
  var full = swimLayoutWidth_(L.LAST);
  var width = Math.min(900, full - 40), height = Math.round(width * 9 / 16);
  var top = cur + 1, rows = Math.ceil((height + 12) / SWIM_ROW_H);
  L.layout.images.push({ fileId: ff.fileId, row: top, x: Math.round((full - width) / 2), offsetY: 6, width: width, height: height, fit: true });
  swimKeepEnd_(L, 'finalFrame', top + rows - 1);
  L.cur = top + rows + 1;
}

/**
 * Δύο γραφήματα ή εικόνες δίπλα-δίπλα μέσα στις στήλες A-O (1124 px): πλάτος καθενός, θέση του δεξιού (px) και
 * ύψος εικόνας 16:9. Τα γραφήματα έχουν ύψος 300 px.
 */
var SWIM_PAIR = { width: 546, right: 578, imageHeight: 307 };
var SWIM_CHART_H = 300;
var SWIM_CHART_ROWS = Math.ceil((SWIM_CHART_H + 10) / SWIM_ROW_H);
var SWIM_IMAGE_ROWS = Math.ceil((SWIM_PAIR.imageHeight + 8) / SWIM_ROW_H);

/** Η ενότητα «Γραφήματα»: δύο ανά σειρά, κάθε σειρά ολόκληρη σε μία σελίδα. Επιστρέφει την επόμενη γραμμή. */
function swimPlaceCharts_(L, specs, cur, W) {
  var g = L.g, seen = {};
  // Σταθερό κλειδί κάθε γραφήματος (είδος και τίτλος): με αυτό βρίσκεται η εικόνα του από το Kinovea.
  specs.forEach(function (spec) {
    var base = spec.type + '|' + spec.title;
    seen[base] = (seen[base] || 0) + 1;
    spec.key = 'chart-' + swimHash_(base + '|' + seen[base]);
  });
  for (var i = 0; i < specs.length; i += 2) {
    cur = swimKeep_(L, cur, 'charts', true);
    if (i === 0) { g.section(cur, swimT_('Γραφήματα'), W); cur++; }
    for (var j = 0; j < 2 && i + j < specs.length; j++) {
      var spec = specs[i + j], pos = swimColumnAt_(j === 0 ? 0 : SWIM_PAIR.right);
      spec.row = cur;
      spec.col = pos.col;
      spec.offsetX = pos.offset;
      spec.width = SWIM_PAIR.width;
      spec.height = SWIM_CHART_H;
      L.layout.charts.push(spec);
    }
    swimKeepEnd_(L, 'charts', cur + SWIM_CHART_ROWS - 1);
    cur += SWIM_CHART_ROWS;
  }
  return cur + 1;
}

/** Όλα τα γραφήματα (όπως στο Excel), δύο ανά σειρά. */
function swimLayoutCharts_(L) {
  var g = L.g, race = L.race, T0 = L.T0, last = L.lastRow, U = L.U, cmp = L.cmp, cur = L.cur;
  var specs = [];
  var add = function (spec) { specs.push(spec); };
  // Οι ονομασίες των σειρών στη γλώσσα του report.
  var tl = function (labels) { return labels.map(swimT_); };
  var C = SWIM_COLORS;
  var trio = [C.pb, C.athlete, C.elite];
  var hasCmp = !!cmp;

  // Ταχύτητα / συχνότητα / μήκος χεριάς ανά τμήμα (με PB και elite όταν υπάρχουν)
  if (hasCmp) {
    add({ type: 'line', title: swimT_('Ταχύτητα ανά τμήμα (m/s)'), ranges: ['A' + cmp.passFirst + ':A' + cmp.passLast, 'G' + cmp.passFirst + ':I' + cmp.passLast],
      colors: trio, vTitle: 'm/s', hTitle: U, labels: tl(['PB', 'Αγώνας', 'Elite']) });
    add({ type: 'line', title: swimT_('Συχνότητα χεριάς (κύκλοι/λεπτό)'), ranges: ['A' + cmp.strokeFirst + ':A' + cmp.strokeLast, 'B' + cmp.strokeFirst + ':D' + cmp.strokeLast],
      colors: trio, vTitle: swimT_('κύκλοι/λεπτό'), hTitle: U, labels: tl(['PB', 'Αγώνας', 'Elite']) });
    add({ type: 'line', title: swimT_('Μήκος χεριάς DPS (m/χεριά)'), ranges: ['A' + cmp.strokeFirst + ':A' + cmp.strokeLast, 'E' + cmp.strokeFirst + ':G' + cmp.strokeLast],
      colors: trio, vTitle: swimT_('m/χεριά'), hTitle: U, labels: tl(['PB', 'Αγώνας', 'Elite']) });
    add({ type: 'line', title: swimT_('Διαφορά χρόνου από PB και elite (s)'), ranges: ['A' + cmp.passFirst + ':A' + cmp.passLast, 'E' + cmp.passFirst + ':F' + cmp.passLast],
      colors: [C.pb, C.elite], vTitle: swimT_('s (+ πιο αργά)'), hTitle: U, labels: tl(['Δ από PB', 'Δ από elite']) });
  } else {
    add({ type: 'line', title: swimT_('Ταχύτητα ανά τμήμα (m/s)'), ranges: ['A' + T0 + ':A' + last, 'C' + T0 + ':C' + last], colors: [C.athlete], vTitle: 'm/s', hTitle: U, labels: tl(['Αγώνας']) });
    add({ type: 'line', title: swimT_('Συχνότητα χεριάς (κύκλοι/λεπτό)'), ranges: ['A' + T0 + ':A' + last, 'I' + T0 + ':I' + last], colors: [C.sr], vTitle: swimT_('κύκλοι/λεπτό'), hTitle: U, labels: tl(['Αγώνας']) });
    add({ type: 'line', title: swimT_('Μήκος χεριάς DPS (m/χεριά)'), ranges: ['A' + T0 + ':A' + last, 'J' + T0 + ':J' + last], colors: [C.dps], vTitle: swimT_('m/χεριά'), hTitle: U, labels: tl(['Αγώνας']) });
  }
  add({ type: 'combo', title: swimT_('Συχνότητα – μήκος χεριάς – ταχύτητα'), ranges: ['A' + T0 + ':A' + last, 'I' + T0 + ':I' + last, 'J' + T0 + ':J' + last, 'C' + T0 + ':C' + last],
    colors: [C.sr, C.dps, C.athlete], seriesTypes: ['bars', 'line', 'line'], secondAxis: [1, 2], vTitle: swimT_('κύκλοι/λεπτό'), v2Title: swimT_('m/χεριά · m/s'), hTitle: U,
    labels: tl(['Συχνότητα', 'Μήκος χεριάς', 'Ταχύτητα']) });
  if (L.free) {
    add({ type: 'combo', title: swimT_('Καθαρή κολύμβηση: χρόνος και μεταβολή ταχύτητας'),
      ranges: ['A' + L.free.first + ':A' + L.free.last, 'B' + L.free.first + ':B' + L.free.last, 'D' + L.free.first + ':D' + L.free.last],
      colors: [C.athlete, C.dak], seriesTypes: ['bars', 'line'], secondAxis: [1], vTitle: 's', v2Title: 'm/s', labels: tl(['Χρόνος', 'Μεταβολή ταχύτητας']) });
  }
  if (L.p50First !== null) {
    var f = L.p50First, l = L.p50Last;
    add({ type: 'combo', title: swimTF_('Ανά 50{0}: χρόνος, χεριές και συχνότητα', U), ranges: ['A' + f + ':A' + l, 'B' + f + ':B' + l, 'D' + f + ':D' + l, 'E' + f + ':E' + l],
      colors: [C.athlete, C.pb, C.sr], seriesTypes: ['bars', 'bars', 'line'], secondAxis: [2], vTitle: swimT_('s · χεριές'), v2Title: swimT_('κύκλοι/λεπτό'),
      labels: tl(['Χρόνος', 'Χεριές', 'Συχνότητα']) });
    add({ type: 'combo', title: swimTF_('Swolf & ΔΑΚ ανά 50{0}', U), ranges: ['A' + f + ':A' + l, 'G' + f + ':G' + l, 'H' + f + ':H' + l],
      colors: [C.swolf, C.dak], seriesTypes: ['bars', 'bars'], secondAxis: [1], vTitle: 'Swolf', v2Title: swimT_('ΔΑΚ'), labels: tl(['Swolf', 'ΔΑΚ']) });
    if (hasCmp && cmp.p50First) {
      add({ type: 'combo', title: swimTF_('ΔΑΚ ανά 50{0}: PB – αγώνας – elite', U), ranges: ['A' + cmp.p50First + ':A' + cmp.p50Last, 'E' + cmp.p50First + ':G' + cmp.p50Last],
        colors: trio, seriesTypes: ['bars', 'bars', 'bars'], vTitle: swimT_('ΔΑΚ'), labels: tl(['PB', 'Αγώνας', 'Elite']) });
    }
    add({ type: 'combo', title: swimTF_('ΔΑΚ & ταχύτητα ανά 50{0}', U), ranges: ['A' + f + ':A' + l, 'H' + f + ':H' + l, 'I' + f + ':I' + l],
      colors: [C.dak, C.athlete], seriesTypes: ['bars', 'line'], secondAxis: [1], vTitle: swimT_('ΔΑΚ'), v2Title: 'm/s', labels: tl(['ΔΑΚ', 'Ταχύτητα']) });
  }
  if (L.turnFirst !== null) {
    if (hasCmp && cmp.turnFirst) {
      add({ type: 'column', title: swimMark15Text_(L.race, swimTF_('Στροφές -5/+15{0}: PB – αγώνας – elite (s)', U)), ranges: ['A' + cmp.turnFirst + ':A' + cmp.turnLast, 'B' + cmp.turnFirst + ':D' + cmp.turnLast],
        colors: trio, vTitle: 's', labels: tl(['PB', 'Αγώνας', 'Elite']) });
      add({ type: 'column', title: swimMark15Text_(L.race, swimTF_('Στροφές τοίχος → +15{0}: PB – αγώνας – elite (s)', U)), ranges: ['A' + cmp.turnFirst + ':A' + cmp.turnLast, 'E' + cmp.turnFirst + ':G' + cmp.turnLast],
        colors: trio, vTitle: 's', labels: tl(['PB', 'Αγώνας', 'Elite']) });
    }
    var tcr = function (key) { return swimTurnColL_(key) + L.turnFirst + ':' + swimTurnColL_(key) + L.turnLast; };
    add({ type: 'combo', title: swimMark15Text_(L.race, swimTF_('Στροφές: χρόνος -5/+15{0} και μέση ταχύτητα', U)), ranges: ['A' + L.turnFirst + ':A' + L.turnLast, tcr('inOut'), tcr('inOutVel')],
      colors: [C.athlete, C.dak], seriesTypes: ['bars', 'line'], secondAxis: [1], vTitle: 's', v2Title: 'm/s', labels: tl(['Χρόνος -5/+15', 'Μέση ταχύτητα']).map(function (t) { return swimMark15Text_(L.race, t); }) });
  }
  add({ type: 'pie', title: swimT_('Σύνθεση αγώνα'), ranges: ['A' + L.c1 + ':A' + (L.c1 + 3), 'B' + L.c1 + ':B' + (L.c1 + 3)],
    colors: [C.athlete, C.dak, C.elite, C.sr] });
  if (hasCmp) {
    add({ type: 'column', title: swimT_('Φάσεις: PB – αγώνας – elite (s)'), stacked: true,
      ranges: ['A' + cmp.phaseFirst + ':A' + cmp.phaseLast, 'H' + cmp.phaseFirst + ':K' + cmp.phaseLast],
      colors: [C.athlete, C.dak, C.elite, C.sr], vTitle: 's', labels: tl(['Εκκίνηση', 'Στροφές', 'Τερματισμός', 'Κολύμβηση']) });
  }
  if (L.bench) {
    var bh = L.bench;
    if (bh.helper && bh.start) {
      add({ type: 'column', title: swimMark15Text_(L.race, swimTF_('Εκκίνηση 0-15{0}: επίπεδα και αθλητής (s)', U)), stacked: true,
        ranges: ['A' + bh.helper.first + ':A' + bh.helper.last, 'B' + bh.helper.first + ':C' + bh.helper.last],
        colors: [C.elite, C.dak], vTitle: 's', labels: tl(['Επίπεδα 2015–2024', 'Αθλητής']) });
    }
    if (bh.helper && bh.turn) {
      add({ type: 'column', title: swimMark15Text_(L.race, swimTF_('Στροφή τοίχος → +15{0}: επίπεδα και αθλητής (s)', U)), stacked: true,
        ranges: ['A' + bh.helper.first + ':A' + bh.helper.last, 'D' + bh.helper.first + ':E' + bh.helper.last],
        colors: [C.elite, C.dak], vTitle: 's', labels: tl(['Επίπεδα 2015–2024', 'Αθλητής']) });
    }
    if (bh.im && bh.im.length >= 3) {
      add({ type: 'radar', title: swimT_('Στροφές μικτής: αθλητής και επίπεδα'), ranges: ['A' + bh.im[0] + ':A' + bh.im[bh.im.length - 1],
        'C' + bh.im[0] + ':C' + bh.im[bh.im.length - 1], 'E' + bh.im[0] + ':E' + bh.im[bh.im.length - 1], 'H' + bh.im[0] + ':H' + bh.im[bh.im.length - 1]],
        colors: [C.elite, C.pb, C.dak], labels: tl(['Ολυμπ./Παγκ. 1ος', 'Top 8', 'Αθλητής']) });
    }
  }
  if (L.extra.legs) {
    add({ type: 'pie', title: swimT_(race.relay ? 'Διαδρομές: ποσοστό του χρόνου' : 'Συμμετοχή των στυλ στον χρόνο'),
      ranges: ['A' + L.extra.legs.first + ':A' + L.extra.legs.last, 'B' + L.extra.legs.first + ':B' + L.extra.legs.last],
      colors: [C.athlete, C.dak, C.elite, C.sr] });
  }
  if (L.extra.finalists) {
    var fx = L.extra.finalists;
    add({ type: 'line', title: swimTF_('Ανά 50{0}: αθλητής – μ.ο. τελικού – καλύτερος (s)', U),
      ranges: ['A' + fx.first + ':A' + fx.last, 'B' + fx.first + ':D' + fx.last], colors: [C.athlete, C.pb, C.elite], vTitle: 's',
      labels: tl(['Αθλητής', 'Μέσος όρος τελικού', 'Καλύτερος']) });
  }
  L.cur = swimPlaceCharts_(L, specs, cur, L.LAST);
}

// ---------------------------------------------------------------------------------------------
// Τεχνική ανάλυση εκκινήσεων και στροφών (από το Kinovea: τιμές ανά φάση, γωνίες, στιγμιότυπα)
// ---------------------------------------------------------------------------------------------

/**
 * Οι τιμές που στέλνει το Kinovea για κάθε φάση: κλειδί, ετικέτα, μονάδα (s χρόνος, d απόσταση, v ταχύτητα,
 * n πλήθος, r συχνότητα), είδος φάσης και ποια τιμή είναι η καλύτερη (min / max, κενό όταν δεν έχει νόημα).
 */
var SWIM_TECH_METRICS = [
  { key: 'reaction', label: 'Αντίδραση – πρώτη κίνηση', unit: 's', kind: 'start', best: 'min' },
  { key: 'handsOff', label: 'Χέρια φεύγουν από τον βατήρα', unit: 's', kind: 'start', best: 'min' },
  { key: 'backFoot', label: 'Πίσω πόδι φεύγει', unit: 's', kind: 'start', best: 'min' },
  { key: 'blockTime', label: 'Αποδέσμευση (μπροστινό πόδι)', unit: 's', kind: 'start', best: 'min' },
  { key: 'blockPhase', label: 'Φάση βατήρα: πρώτη κίνηση → αποδέσμευση', unit: 's', kind: 'start', best: 'min' },
  { key: 'flight', label: 'Πτήση: αποδέσμευση → είσοδος', unit: 's', kind: 'start' },
  // 2.27.0: η είσοδος του κεφαλιού (Kinovea 2.41.0, head: η ετικέτα της)· οι αναλύσεις πριν από αυτό με την είσοδο των χεριών
  // (label). Συγκρίνεται μόνο με το ίδιο είδος εισόδου (swimTechCompare_).
  { key: 'entryTime', label: 'Είσοδος χεριών', head: 'Είσοδος κεφαλιού', unit: 's', kind: 'start', best: 'min' },
  { key: 'entryDist', label: 'Απόσταση εισόδου χεριών', head: 'Απόσταση εισόδου κεφαλιού', unit: 'd', kind: 'start', best: 'max' },
  // 2.20.0: η ταχύτητα από το σήμα ως την είσοδο (Kinovea 2.35.0· 2.41.0 του κεφαλιού).
  { key: 'sigEntryVel', label: 'Μέση ταχύτητα σήμα → είσοδος χεριών', head: 'Μέση ταχύτητα σήμα → είσοδος κεφαλιού', unit: 'v', kind: 'start', best: 'max' },
  { key: 'in5', label: 'Προσέγγιση: -5 → τοίχος', unit: 's', kind: 'turn', best: 'min' },
  { key: 'lastStrokeGap', label: 'Τελευταία χεριά → τοίχος', unit: 's', kind: 'turn' },
  { key: 'lastStrokeDist', label: 'Απόσταση τελευταίας χεριάς από τον τοίχο', unit: 'd', kind: 'turn' },
  { key: 'rotation', label: 'Περιστροφή: αρχή → επαφή', unit: 's', kind: 'turn', best: 'min' },
  { key: 'contact', label: 'Επαφή στον τοίχο: επαφή → αποκόλληση', unit: 's', kind: 'turn', best: 'min' },
  { key: 'turnTime', label: 'Χρόνος στροφής', unit: 's', kind: 'turn', best: 'min' },
  { key: 't5', label: 'Χρόνος στα 5', unit: 's', kind: 'start', best: 'min' },
  { key: 't10', label: 'Χρόνος στα 10', unit: 's', kind: 'start', best: 'min' },
  { key: 't15', label: 'Χρόνος στα 15', unit: 's', kind: 'start', best: 'min' },
  { key: 'out5', label: 'Τοίχος → +5', unit: 's', kind: 'turn', best: 'min' },
  { key: 'out10', label: 'Τοίχος → +10', unit: 's', kind: 'turn', best: 'min' },
  { key: 'out15', label: 'Τοίχος → +15', unit: 's', kind: 'turn', best: 'min' },
  { key: 'inOut5', label: '-5 → +5', unit: 's', kind: 'turn', best: 'min' },
  { key: 'inOut10', label: '-5 → +10', unit: 's', kind: 'turn', best: 'min' },
  { key: 'inOut15', label: '-5 → +15', unit: 's', kind: 'turn', best: 'min' },
  { key: 'v0_5', label: 'Ταχύτητα 0 → 5', unit: 'v', kind: 'both', best: 'max' },
  { key: 'v5_10', label: 'Ταχύτητα 5 → 10', unit: 'v', kind: 'both', best: 'max' },
  { key: 'v10_15', label: 'Ταχύτητα 10 → 15', unit: 'v', kind: 'both', best: 'max' },
  { key: 'underwater', label: 'Υποβρύχια φάση (έως την έξοδο)', unit: 's', kind: 'both' },
  { key: 'kicks', label: 'Υποβρύχιοι δελφινισμοί', unit: 'n', kind: 'both' },
  { key: 'kickRate', label: 'Συχνότητα δελφινισμών', unit: 'r', kind: 'both' },
  { key: 'kickDist', label: 'Απόσταση ανά δελφινισμό', unit: 'd', kind: 'both' },
  { key: 'breakoutTime', label: 'Έξοδος από το νερό', unit: 's', kind: 'both' },
  { key: 'breakoutDist', label: 'Απόσταση εξόδου (κεφάλι)', unit: 'd', kind: 'both' },
  // 2.9.8: οι ταχύτητες της εξόδου. Πριν από αυτήν (εκκίνηση: από την είσοδο και από την αποδέσμευση· στροφή: από την
  // αποκόλληση, η ίδια τιμή με πριν με άλλο όνομα) και μετά από αυτήν έως τα 15. Όχι από απόσταση που εκτιμήθηκε από τους χρόνους.
  { key: 'uwVel', label: 'Μέση ταχύτητα υποβρύχιας φάσης (είσοδος → έξοδος)', unit: 'v', kind: 'start', best: 'max' },
  { key: 'pushVel', label: 'Μέση ταχύτητα αποδέσμευση → έξοδος', unit: 'v', kind: 'start', best: 'max' },
  { key: 'uwVel', label: 'Μέση ταχύτητα αποκόλληση → έξοδος', unit: 'v', kind: 'turn', best: 'max' },
  { key: 'bo15Vel', label: 'Μέση ταχύτητα έξοδος → 15', unit: 'v', kind: 'both', best: 'max' },
  { key: 'firstStroke', label: 'Πρώτη χεριά μετά την έξοδο', unit: 's', kind: 'both' }
];

/**
 * Ετικέτα μιας τιμής με τη μονάδα: "Χρόνος στα 5μ. (s)", "Ταχύτητα 0 → 5μ. (m/s)". head: η είσοδος είναι του κεφαλιού
 * (2.27.0: "Είσοδος κεφαλιού (s)", αλλιώς των χεριών).
 */
function swimTechLabel_(m, U, head) {
  var label = swimT_(head && m.head ? m.head : m.label);
  if (/(στα|\+|-) ?(5|10|15)$/.test(m.label) || /→ \+?(5|10|15)$/.test(m.label)) label += U;
  var unit = { s: 's', d: U, v: 'm/s', n: '', r: swimT_('δελφ./s') }[m.unit];
  return unit ? label + ' (' + unit + ')' : label;
}

function swimTechFormat_(m) {
  return { s: SWIM_FMT.time, d: SWIM_FMT.vel, v: SWIM_FMT.vel, n: SWIM_FMT.int, r: SWIM_FMT.vel }[m.unit] || SWIM_FMT.vel;
}

/** Τίτλος μιας φάσης: "Εκκίνηση", "Στροφή 50μ.", "Εκκίνηση 2" (προπόνηση), στη γλώσσα του report ("Turn 50m"). */
function swimPhaseTitle_(p, race) {
  var U = race && race.poolUnit === 'yd' ? 'yd' : 'μ.';
  if (race.kind === 'training') return swimL_((p.kind === 'turn' ? 'Στροφή ' : 'Εκκίνηση ') + (p.attempt || 1));
  return swimL_(p.kind === 'turn' ? 'Στροφή ' + p.wall + U : 'Εκκίνηση');
}

/** Οι φάσεις της τεχνικής ανάλυσης με τις γωνίες τους. */
function swimTechPhases_(race) {
  var tech = race.tech || { phases: [], angles: [], snapshots: [] };
  return tech.phases.map(function (p) {
    return { id: p.id, kind: p.kind, wall: p.wall, attempt: p.attempt, values: p.values || {}, entryHead: p.entryHead === true,
      angles: tech.angles.filter(function (a) { return a.phase === p.id; }) };
  });
}

/** Οι τιμές που έχουν δεδομένα σε τουλάχιστον μία φάση του είδους (με τη σειρά του SWIM_TECH_METRICS). */
function swimTechMetricsFor_(phases, kind) {
  return SWIM_TECH_METRICS.filter(function (m) {
    return (m.kind === kind || m.kind === 'both') && phases.some(function (p) { return swimNum_(p.values[m.key]) !== null; });
  });
}

function swimTechAngleNames_(phases) {
  var names = [];
  phases.forEach(function (p) { (p.angles || []).forEach(function (a) { if (names.indexOf(a.name) < 0) names.push(a.name); }); });
  return names;
}

/** Γωνίες που δεν ανήκουν σε φάση (π.χ. μετρήθηκαν πριν οριστεί η προσπάθεια). */
function swimTechLooseAngles_(race) {
  var tech = race.tech || { phases: [], angles: [] };
  var ids = {};
  tech.phases.forEach(function (p) { ids[p.id] = true; });
  return tech.angles.filter(function (a) { return !ids[a.phase]; });
}

/**
 * Η δομή της τεχνικής ανάλυσης για την υπογραφή του layout: φάσεις, ποιες τιμές και γωνίες εμφανίζονται, στιγμιότυπα.
 * Οι ίδιες οι τιμές και τα σχόλια γράφονται σε κάθε ενημέρωση χωρίς να ξαναφτιάχνεται το φύλλο.
 */
function swimTechSignature_(race, extras) {
  var tech = race.tech || { phases: [], angles: [], snapshots: [], values: {} };
  var evals = swimTechEvalList_(race);
  if (!tech.phases.length && !tech.snapshots.length && !tech.angles.length && !(tech.values && tech.values.notes) && !evals.length) return '';
  var phases = swimTechPhases_(race);
  var parts = ['start', 'turn'].map(function (kind) {
    var list = phases.filter(function (p) { return p.kind === kind; });
    return [kind, list.map(function (p) { return p.id + '@' + p.wall + '#' + p.attempt; }).join(','),
      swimTechMetricsFor_(list, kind).map(function (m) { return m.key; }).join(','), swimTechAngleNames_(list).join(',')].join(':');
  });
  parts.push(swimTechLooseAngles_(race).map(function (a) { return a.id + ':' + a.name; }).join(','));
  parts.push(tech.snapshots.map(function (s) {
    return [s.id, s.phase, s.fileId, s.eliteFileId, swimSnapshotHeight_(swimSnapshotText_(s))].join(':');
  }).join(','));
  parts.push(tech.values && tech.values.notes ? 'notes' + swimSnapshotHeight_(tech.values.notes) : '');
  // 2.13.0: οι αξιολογήσεις γράφονται στην ανακατασκευή: κάθε αλλαγή τους (και της προόδου) ξαναφτιάχνει το φύλλο.
  if (evals.length) parts.push(swimHash_(JSON.stringify(evals) + JSON.stringify(extras && extras.evalHistory ? extras.evalHistory : null)));
  // 2.17.0: οι συγκρίσεις (η προηγούμενη ανάλυση, το elite, τα Επίπεδα), τα χρώματα των Δ και ποιες τιμές έχουν οι μέσοι όροι.
  if (race.kind === 'training' && SWIM_TECH_V2) {
    parts.push('v217');
    parts.push(swimTechCompareSig_(extras && extras.techCompare));
    parts.push(extras && extras.tcSig ? swimHash_(extras.tcSig) : '');
    parts.push(['turn', 'start'].map(function (k) { return Object.keys(swimTechMeans_(phases, k).values).sort().join(','); }).join('/'));
  }
  return swimHash_(parts.join('|'));
}

/**
 * Πίνακας τιμών: γραμμές οι τιμές (ετικέτα στις στήλες A-C), στήλες οι φάσεις από τη D (+ καλύτερη και μέσος όρος όταν
 * είναι πολλές). Πάνω από 10 φάσεις (π.χ. οι 29 στροφές των 1500μ.) χωρίζονται σε διαδοχικούς πίνακες.
 * Οι τιμές μπαίνουν στο layout.inputs.blocks (ενημερώνονται χωρίς ανακατασκευή του φύλλου).
 * Επιστρέφει { tables: [{first, last, header, cols, c0, phases}], lines, next }.
 */
function swimTechTable_(L, phases, kind, row, title, writeSection) {
  var g = L.g, race = L.race, U = L.U, W = L.LAST, V0 = SWIM_TECH_V0;
  var metrics = swimTechMetricsFor_(phases, kind);
  var angleNames = swimTechAngleNames_(phases);
  if (!metrics.length && !angleNames.length) return null;
  var many = phases.length > 1;
  var per = W - (V0 - 1) - (many ? 2 : 0);
  // 2.27.0: η είσοδος του κεφαλιού όταν είναι όλων των εκκινήσεων του πίνακα (το Kinovea περνά μια ανάλυση ολόκληρη).
  var head = kind === 'start' && phases.length > 0 && phases.every(function (p) { return p.entryHead === true; });
  var lines = metrics.map(function (m) {
    return { key: m.key, label: swimTechLabel_(m, U, head), fmt: swimTechFormat_(m), best: m.best || '',
      get: function (p) { return swimNum_(p.values[m.key]); } };
  });
  angleNames.forEach(function (name) {
    // Το όνομα της γωνίας από το Kinovea (ελληνικά) στη γλώσσα του report, όπως στο Kinovea.
    lines.push({ key: 'angle:' + name, label: (/^γωνία/i.test(name) ? swimL_(name) : swimT_('Γωνία: ') + swimL_(name)) + ' (°)', fmt: '0.0', best: '',
      get: function (p) { var a = (p.angles || []).filter(function (x) { return x.name === name; })[0]; return a ? a.deg : null; } });
  });

  var chunks = [];
  for (var i = 0; i < phases.length; i += per) chunks.push(phases.slice(i, i + per));
  var r = row, tables = [], ranges = lines.map(function () { return []; });
  chunks.forEach(function (chunk, ci) {
    // Κάθε πίνακας ολόκληρος σε μία σελίδα, ο πρώτος μαζί με τον τίτλο της ενότητας (writeSection).
    r = swimKeep_(L, r, 'techTable');
    if (ci === 0 && writeSection) r = writeSection(r);
    g.set(r, 1, chunks.length > 1 ? title + ' (' + (ci + 1) + '/' + chunks.length + ')' : title, { bold: true, color: SWIM_COLORS.title, size: 10 });
    g.merge(r, 1, r, W);
    var hdr = [swimT_('Τιμή'), '', ''];
    chunk.forEach(function (p) { hdr.push(swimPhaseTitle_(p, race)); });
    if (many) hdr.push(swimT_('Καλύτερη'), swimT_('Μέσος όρος'));
    g.headers(r + 1, hdr);
    g.merge(r + 1, 1, r + 1, V0 - 1);
    var first = r + 2, values = [];
    var lastValueCol = swimColLetter_(V0 + chunk.length - 1);
    lines.forEach(function (line, li) {
      var rr = first + li, vr = [];
      g.set(rr, 1, line.label, { bg: SWIM_COLORS.label, bold: true, color: SWIM_COLORS.title, size: 9, align: 'left', fmt: '@', wrap: true });
      for (var c = 2; c < V0; c++) g.set(rr, c, '', { bg: SWIM_COLORS.label });
      g.merge(rr, 1, rr, V0 - 1);
      chunk.forEach(function (p, j) {
        g.set(rr, V0 + j, '', swimF_(line.fmt, 'auto'));
        var v = line.get(p);
        vr.push(v === null || v === undefined ? '' : swimV_(v));
      });
      values.push(vr);
      ranges[li].push(swimColLetter_(V0) + rr + ':' + lastValueCol + rr);
    });
    L.layout.inputs.blocks.push({ r: first, c: V0, values: values });
    tables.push({ first: first, last: first + lines.length - 1, header: r + 1, cols: chunk.length, c0: V0, width: hdr.length, phases: chunk });
    swimKeepEnd_(L, 'techTable', first + lines.length - 1);
    r = first + lines.length + 1;
  });
  if (many) {
    // Καλύτερη και μέσος όρος από όλες τις φάσεις (από όλους τους πίνακες).
    tables.forEach(function (tbl) {
      lines.forEach(function (line, li) {
        var rr = tbl.first + li, all = ranges[li].join(',');
        var bestFn = line.best === 'min' ? 'MIN' : (line.best === 'max' ? 'MAX' : '');
        g.set(rr, V0 + tbl.cols, bestFn ? '=IF(COUNT(' + all + ')=0,"",' + bestFn + '(' + all + '))' : '', swimF_(line.fmt, 'formula'));
        g.set(rr, V0 + tbl.cols + 1, '=IF(COUNT(' + all + ')=0,"",AVERAGE(' + all + '))', swimF_(line.fmt, 'formula'));
      });
    });
  }
  tables.forEach(function (tbl) { g.box(tbl.header, 1, tbl.last, tbl.width); });
  return { tables: tables, lines: lines, next: r };
}

/** Πρώτη στήλη τιμών στους πίνακες της τεχνικής ανάλυσης (οι A-C είναι η ετικέτα). */
var SWIM_TECH_V0 = 4;

/** Γωνίες χωρίς φάση: όνομα, χρόνος στο βίντεο, μοίρες. */
function swimTechLooseTable_(L, row, writeSection) {
  var g = L.g, loose = swimTechLooseAngles_(L.race), V0 = SWIM_TECH_V0;
  if (!loose.length) return row;
  row = swimKeep_(L, row, 'looseAngles');
  if (writeSection) row = writeSection(row);
  g.set(row, 1, swimT_('Γωνίες'), { bold: true, color: SWIM_COLORS.title, size: 10 });
  g.merge(row, 1, row, L.LAST);
  g.headers(row + 1, [swimT_('Γωνία'), '', '', swimT_('Χρόνος (s)'), swimT_('Μοίρες (°)')]);
  g.merge(row + 1, 1, row + 1, V0 - 1);
  var values = [];
  loose.forEach(function (a, i) {
    var r = row + 2 + i;
    g.set(r, 1, swimL_(a.name), { bg: SWIM_COLORS.label, bold: true, color: SWIM_COLORS.title, size: 9, align: 'left', fmt: '@', wrap: true });
    for (var c = 2; c < V0; c++) g.set(r, c, '', { bg: SWIM_COLORS.label });
    g.merge(r, 1, r, V0 - 1);
    g.set(r, V0, '', swimF_(SWIM_FMT.time, 'auto'));
    g.set(r, V0 + 1, '', swimF_('0.0', 'auto'));
    values.push([swimV_(a.t, 2), swimV_(a.deg, 1)]);
  });
  L.layout.inputs.blocks.push({ r: row + 2, c: V0, values: values });
  g.box(row + 1, 1, row + 1 + loose.length, V0 + 1);
  swimKeepEnd_(L, 'looseAngles', row + 1 + loose.length);
  return row + loose.length + 3;
}

/**
 * 2.16.0: το πλαίσιο μιας εικόνας μόνης της στη σελίδα: όλο το πλάτος των στηλών, με το ύψος του σχήματός της (16:9 όταν δεν είναι
 * γνωστό), όχι ψηλότερο απ' όσο αφήνει η σελίδα μαζί με ό,τι μπαίνει πάνω και κάτω της (rest, px). Οι γραμμές του φύλλου που πιάνει.
 */
function swimBigImage_(L, w, h, rest) {
  var full = swimLayoutWidth_(L.LAST);
  var aspect = w > 0 && h > 0 ? w / h : 16 / 9;
  var page = L.paging && L.paging.H > 0 ? L.paging.H : swimPdfEstimatedHeight_(full);
  var width = full - 24, height = Math.round(width / aspect);
  var most = Math.max(SWIM_PAIR.imageHeight, page - (rest || 0) - 40);
  if (height > most) {
    height = most;
    width = Math.min(full - 24, Math.round(height * aspect));
  }
  return { x: Math.round((full - width) / 2), width: width, height: height, rows: Math.ceil((height + 8) / SWIM_ROW_H) };
}

/** 2.16.0: μια λίστα αξιολόγησης με περισσότερα σημεία (οι ενιαίες λίστες) δείχνει στο report μόνο όσα βαθμολογήθηκαν. */
var SWIM_EVAL_SHORT = 24;

/** Το κείμενο κάτω από ένα στιγμιότυπο: τα σχόλια και, αν υπάρχει, το σχόλιο του elite καρέ. */
function swimSnapshotText_(s) {
  var text = s.comment || '';
  if (s.eliteComment) text += (text ? '\n' : '') + 'Elite: ' + s.eliteComment;
  return text;
}

/** Ύψος της γραμμής των σχολίων (περίπου 140 χαρακτήρες ανά γραμμή κειμένου). */
function swimSnapshotHeight_(text) {
  return Math.max(40, Math.min(1200, swimTextHeight_(String(text || ' '), swimLayoutWidth_(15), 10, false)));
}

function swimTechSnapshotList_(race, phases) {
  var tech = race.tech || { snapshots: [] };
  var byId = {};
  phases.forEach(function (p) { byId[p.id] = p; });
  // 2.13.0: τα καρέ των λαθών μιας αξιολόγησης μπαίνουν με την αξιολόγηση, όχι στα στιγμιότυπα.
  var evalFiles = {};
  swimTechEvalList_(race).forEach(function (e) { e.frames.forEach(function (f) { evalFiles[f.fileId] = true; }); });
  return tech.snapshots.filter(function (s) {
    return !(String(s.event || '').indexOf('eval:') === 0 && (!s.fileId || evalFiles[s.fileId]));
  }).map(function (s) {
    var o = {};
    for (var k in s) if (Object.prototype.hasOwnProperty.call(s, k)) o[k] = s[k];
    o.phaseTitle = byId[s.phase] ? swimPhaseTitle_(byId[s.phase], race) : '';
    return o;
  });
}

/**
 * Στιγμιότυπα: εικόνα του αθλητή (και το elite καρέ δίπλα), φάση, χρόνος και σχόλια. Οι εικόνες μπαίνουν πάνω από
 * τα κελιά (layout.images) και τα κείμενα στο layout.inputs.blocks (αλλάζουν χωρίς ανακατασκευή).
 */
function swimTechSnapshots_(L, snapshots, row, writeTitle) {
  var g = L.g, W = L.LAST;
  var put = function (r, c, v) { L.layout.inputs.blocks.push({ r: r, c: c, values: [[v]] }); };
  var r = row;
  snapshots.forEach(function (s, i) {
    // Κάθε στιγμιότυπο (τίτλος, εικόνα, σχόλια) σε μία σελίδα· το πρώτο μαζί με τον τίτλο της ενότητας.
    r = swimKeep_(L, r, 'snapshot', true);
    if (i === 0 && writeTitle) r = writeTitle(r);
    // Το γεγονός του αυτόματου στιγμιότυπου (π.χ. «Τελευταία χεριά») πριν από το στάδιο, όταν διαφέρουν
    // (τιμές του Kinovea στα ελληνικά, στη γλώσσα του report).
    var title = [s.phaseTitle || '', swimL_(s.event || ''), s.stage && s.stage !== s.event ? swimL_(s.stage) : '',
      s.t !== null && s.t !== undefined ? 't = ' + swimFormatTime_(s.t) + ' s' : '']
      .filter(function (x) { return x; }).join(' · ');
    g.set(r, 1, '', { bold: true, color: SWIM_COLORS.titleText, bg: SWIM_COLORS.accentDark, size: 10, fmt: '@' });
    for (var c = 2; c <= W; c++) g.set(r, c, '', { bg: SWIM_COLORS.accentDark });
    g.merge(r, 1, r, W);
    g.rowHeights[r] = 24;
    put(r, 1, title || swimT_('Στιγμιότυπο'));

    // Η εικόνα του αθλητή αριστερά και το elite καρέ δεξιά (16:9), με τις ετικέτες τους από κάτω. 2.16.0: χωρίς elite καρέ η εικόνα
    // μόνη της σε όλο το πλάτος, όσο μεγάλη χωρά στη σελίδα με τον τίτλο και τα σχόλια, στο σχήμα της (π.χ. όλες οι οθόνες μιας ομάδας).
    var imgRow = r + 1, n = SWIM_IMAGE_ROWS, rightCol = swimColumnAt_(SWIM_PAIR.right).col;
    if (s.fileId && !s.eliteFileId) {
      var big = swimBigImage_(L, s.w, s.h, swimSnapshotHeight_(swimSnapshotText_(s)) + 24 + 30);
      L.layout.images.push({ fileId: s.fileId, row: imgRow, x: big.x, offsetY: 4, width: big.width, height: big.height, fit: true });
      n = big.rows;
    } else if (s.fileId) L.layout.images.push({ fileId: s.fileId, row: imgRow, x: 0, width: SWIM_PAIR.width, height: SWIM_PAIR.imageHeight });
    else g.set(imgRow, 1, swimT_('(η εικόνα δεν έχει ανέβει ακόμη)'), { italic: true, color: SWIM_COLORS.dim });
    if (s.eliteFileId) {
      L.layout.images.push({ fileId: s.eliteFileId, row: imgRow, x: SWIM_PAIR.right, width: SWIM_PAIR.width, height: SWIM_PAIR.imageHeight });
      g.set(imgRow + n, 1, '', { bold: true, color: SWIM_COLORS.athlete, size: 9, fmt: '@' });
      g.merge(imgRow + n, 1, imgRow + n, rightCol - 1);
      put(imgRow + n, 1, L.race.athlete || swimT_('Αθλητής'));
      g.set(imgRow + n, rightCol, '', { bold: true, color: SWIM_COLORS.eliteText, size: 9, fmt: '@' });
      g.merge(imgRow + n, rightCol, imgRow + n, W);
      put(imgRow + n, rightCol, 'Elite: ' + (s.eliteLabel || ''));
    }

    var cr = imgRow + n + 1;
    var text = swimSnapshotText_(s);
    g.set(cr, 1, '', { wrap: true, size: 10, color: SWIM_COLORS.title, bg: SWIM_COLORS.kpi, valign: 'top', fmt: '@' });
    for (c = 2; c <= W; c++) g.set(cr, c, '', { bg: SWIM_COLORS.kpi });
    g.merge(cr, 1, cr, W);
    g.exactHeights[cr] = swimSnapshotHeight_(text);
    put(cr, 1, text || ' ');
    swimKeepEnd_(L, 'snapshot', cr);
    r = cr + 2;
  });
  return r;
}

/**
 * Οι σημειώσεις του αναλυτή για την τεχνική: ένα κελί σε όλο το πλάτος, με ύψος ανάλογο του κειμένου.
 * Το κείμενο γράφεται σε κάθε ενημέρωση (layout.inputs.blocks) χωρίς ανακατασκευή του φύλλου.
 */
function swimTechNotes_(L, cur, W) {
  var race = L.race, g = L.g;
  var notes = race.tech && race.tech.values && race.tech.values.notes ? String(race.tech.values.notes) : '';
  if (!notes) return cur;
  g.set(cur, 1, '', { wrap: true, color: SWIM_COLORS.title, bg: SWIM_COLORS.kpi, valign: 'top', fmt: '@' });
  for (var c = 2; c <= W; c++) g.set(cur, c, '', { bg: SWIM_COLORS.kpi });
  g.merge(cur, 1, cur, W);
  g.exactHeights[cur] = swimSnapshotHeight_(notes);
  L.layout.inputs.blocks.push({ r: cur, c: 1, values: [[notes]] });
  return cur + 2;
}

/**
 * 2.13.0: οι αξιολογήσεις τεχνικής με τα κείμενα των φύλλων τους: ανά φάση του φύλλου τα σημεία με το αποτέλεσμα (1 ✓, 0 ✗, -1 –,
 * null χωρίς βαθμολογία· σε λίστα λαθών 1 = υπάρχει το λάθος), αν το έβαλε το πρόγραμμα (🤖), τι μέτρησε και η εικόνα ενός λάθους,
 * τα σύνολα και το επίπεδο του πίνακα του φύλλου.
 */
function swimTechEvalList_(race) {
  var tech = race.tech || {};
  var sheets = tech.sheets || {};
  return (tech.evals || []).map(function (e) {
    var sh = sheets[e.sheet];
    if (!sh) return null;
    var good = 0, scored = 0, total = 0, auto = 0, errors = [], frames = [];
    var groups = sh.groups.map(function (gr) {
      var gGood = 0, gScored = 0;
      var items = gr.items.map(function (it) {
        var sc = e.scores[it.key] || {};
        var v = sc.v === undefined ? null : sc.v;
        var item = { n: it.n, key: it.key, text: it.text, level: it.level, cue: it.cue, target: it.target, value: v, auto: !!sc.a,
          measure: sc.m || '', fileId: sc.f || '' };
        item.error = sh.scored ? v === 0 : v === 1;
        if (v !== null && v >= 0) { gScored++; if (v === 1) gGood++; }
        if (sc.a && v !== null) auto++;
        if (item.error) {
          errors.push(item);
          if (item.fileId) frames.push(item);
        }
        return item;
      });
      good += gGood; scored += gScored; total += items.length;
      return { label: gr.label, items: items, good: gGood, scored: gScored, total: items.length };
    });
    return { id: e.id, phase: e.phase, phaseLabel: e.phaseLabel, phaseKind: e.phaseKind, sheet: e.sheet, title: swimNoBrand_(sh.title), source: swimNoBrand_(sh.source),
      scored: sh.scored, date: e.date, notes: e.notes, level: e.level, groups: groups, good: good, scoredCount: scored, total: total,
      auto: auto, errors: errors, frames: frames };
  }).filter(function (e) { return e; });
}

/**
 * 2.16.0: οι τίτλοι και οι πηγές των φύλλων χωρίς το όνομα του οργανισμού των παλιών φύλλων (και στις αναλύσεις που στάλθηκαν πριν τις
 * ενιαίες λίστες): στα reports μόνο τα δικά μας ονόματα.
 */
function swimNoBrand_(s) {
  return String(s || '').replace(/\s*\(British Swimming(?:,\s*([^)]*))?\)/g, function (m, rest) { return rest ? ' (' + rest + ')' : ''; })
    .replace(/British Swimming\s*[–-]\s*/g, '').replace(/\s*[–-]\s*British Swimming/g, '').replace(/British Swimming/g, '')
    .replace(/\s{2,}/g, ' ').trim();
}

/** Το κελί του αποτελέσματος ενός σημείου: κείμενο και χρώματα (✓ πράσινο, ✗ κόκκινο, – γκρι, 🤖 όταν το έβαλε το πρόγραμμα). */
function swimEvalResult_(it, scored) {
  var v = it.value, auto = it.auto ? '🤖' : '';
  if (v === null || v === undefined) return { text: '·', bg: null, color: SWIM_COLORS.dim };
  if (v < 0) return { text: '–', bg: '#EEF1F4', color: SWIM_COLORS.dim };
  var good = scored ? v === 1 : v === 0;
  var text = scored ? (v === 1 ? '✓' : '✗') : (v === 1 ? swimT_('ναι') : swimT_('όχι'));
  return good ? { text: auto + text, bg: '#E3F6EC', color: '#1B7F4B' } : { text: auto + text, bg: '#FDE8E8', color: '#C62828' };
}

/** Η γραμμή του συνόλου μιας αξιολόγησης: ✓ / σημεία (ή τα λάθη που υπάρχουν) και το επίπεδο. */
function swimEvalSummary_(e) {
  var parts = [];
  if (e.scored) parts.push(swimTF_('Σύνολο {0}/{1}', e.good, e.total) + (e.scoredCount < e.total ? swimTF_(' (βαθμολογήθηκαν {0})', e.scoredCount) : ''));
  else parts.push(swimTF_('Λάθη που υπάρχουν: {0} από {1}', e.errors.length, e.total));
  if (e.level && e.level.text) {
    parts.push((e.level.label ? e.level.label + ': ' : '') + e.level.text +
      (e.level.level !== null && e.level.levels ? swimTF_(' (από {0} επίπεδα, 1 = καλύτερο)', e.level.levels) : ''));
  }
  return parts.join(' · ');
}

/**
 * 2.13.0: η ενότητα των αξιολογήσεων τεχνικής: για κάθε αξιολόγηση ο τίτλος (προσπάθεια, φύλλο), η πηγή, το σύνολο και το επίπεδο, ο
 * πίνακας των σημείων ανά φάση (αποτέλεσμα, μέτρηση, τι να διορθώσει), οι σημειώσεις και τα καρέ των λαθών ανά δύο· στο τέλος η
 * πρόοδος του αθλητή με κάθε φύλλο (extras.evalHistory). Όλα γράφονται στην ανακατασκευή του φύλλου (μέρος της υπογραφής).
 */
function swimTechEvals_(L, cur, W, head, opts) {
  var g = L.g;
  opts = opts || {};
  var evals = swimTechEvalList_(L.race);
  if (!evals.length) return cur;
  var full = function (r, text, fmt) {
    g.set(r, 1, text, fmt);
    for (var c = 2; c <= W; c++) g.set(r, c, '', { bg: fmt.bg });
    g.merge(r, 1, r, W);
  };
  evals.forEach(function (e, i) {
    cur = swimKeep_(L, cur, 'eval');
    if (i === 0 && head) cur = head(cur);
    full(cur, [opts.noPrefix ? '' : swimT_('Αξιολόγηση τεχνικής'), swimL_(e.phaseLabel), e.title].filter(function (x) { return x; }).join(' · '),
      { bold: true, color: SWIM_COLORS.titleText, bg: SWIM_COLORS.accentDark, size: 11, fmt: '@' });
    g.rowHeights[cur] = 26;
    cur++;
    full(cur, [swimEvalSummary_(e), e.source, e.date].filter(function (x) { return x; }).join('  ·  '),
      { bold: true, color: SWIM_COLORS.text, bg: SWIM_COLORS.kpi, size: 9, fmt: '@', wrap: true });
    g.rowHeights[cur] = 22;
    cur++;
    // 2.16.0: μια ενιαία λίστα (πολλά σημεία) με τα σημεία που βαθμολογήθηκαν μόνο (και όσα «δεν φαίνονται»): το report δείχνει ό,τι
    // κρίθηκε, όχι δεκάδες κενές γραμμές.
    var only = e.total > SWIM_EVAL_SHORT;
    var shown = 0;
    e.groups.forEach(function (gr) { gr.items.forEach(function (it) { if (it.value !== null) shown++; }); });
    if (only) {
      full(cur, shown ? swimTF_('Τα {0} σημεία με απάντηση (η λίστα έχει {1}).', shown, e.total) : swimT_('Κανένα σημείο δεν βαθμολογήθηκε ακόμη.'),
        { italic: true, color: SWIM_COLORS.dim, size: 8, fmt: '@' });
      cur++;
    }
    var top = cur;
    // 2.17.0: με σύγκριση, το αποτέλεσμα της προηγούμενης ανάλυσης στο ίδιο φύλλο κριτηρίων (με ↑ όταν διορθώθηκε, ↓ όταν χάλασε).
    var pe = opts.prev && opts.prev.evals ? opts.prev.evals.filter(function (x) { return x.sheet === e.sheet; })[0] : null;
    var prevItems = {};
    if (pe) pe.groups.forEach(function (gr) { gr.items.forEach(function (it) { prevItems[it.key] = it; }); });
    var pc = pe ? 1 : 0;
    if (!only || shown) {
      if (pe) {
        g.headers(cur, ['#', swimT_('Σημείο'), '', '', '', '', '', opts.nowLabel || swimT_('Αποτέλεσμα'), opts.prev.label || swimT_('Προηγούμενη'),
          swimT_('Μέτρηση'), '', swimT_('Τι να διορθώσει'), '', '', ''], 1);
        g.merge(cur, 2, cur, 7); g.merge(cur, 10, cur, 11); g.merge(cur, 12, cur, 15);
      } else {
        g.headers(cur, ['#', swimT_('Σημείο'), '', '', '', '', '', '', opts.nowLabel || swimT_('Αποτέλεσμα'), swimT_('Μέτρηση'), '', swimT_('Τι να διορθώσει'), '', '', ''], 1);
        g.merge(cur, 2, cur, 8); g.merge(cur, 10, cur, 11); g.merge(cur, 12, cur, 15);
      }
      g.rowHeights[cur] = 24;
      cur++;
    }
    e.groups.forEach(function (gr) {
      var items = only ? gr.items.filter(function (it) { return it.value !== null; }) : gr.items;
      if (!items.length) return;
      full(cur, gr.label + (e.scored ? '   ' + gr.good + '/' + (only ? gr.scored : gr.total) : ''), { bold: true, color: SWIM_COLORS.text, bg: SWIM_COLORS.phase, size: 9, fmt: '@' });
      g.rowHeights[cur] = 20;
      cur++;
      items.forEach(function (it) {
        var res = swimEvalResult_(it, e.scored);
        var measure = it.measure + (it.measure && it.target ? '\n' + swimT_('στόχος ') + it.target : '');
        var cue = it.error ? it.cue : '';
        g.set(cur, 1, it.n, { align: 'center', size: 9, color: SWIM_COLORS.dim, fmt: '@' });
        g.set(cur, 2, it.text, { wrap: true, size: 9, color: SWIM_COLORS.text, fmt: '@' });
        for (var c = 3; c <= 8 - pc; c++) g.set(cur, c, '', {});
        g.merge(cur, 2, cur, 8 - pc);
        g.set(cur, 9 - pc, res.text, { bold: true, align: 'center', bg: res.bg || undefined, color: res.color, size: 10, fmt: '@' });
        if (pe) {
          var pit = prevItems[it.key];
          var pres = pit ? swimEvalResult_(pit, pe.scored) : { text: '·' };
          var nowGood = it.value !== null && it.value >= 0 && !it.error, nowBad = it.error;
          var prevGood = pit && pit.value !== null && pit.value >= 0 && !pit.error, prevBad = pit && pit.error;
          var arrow = nowGood && prevBad ? ' ↑' : (nowBad && prevGood ? ' ↓' : '');
          g.set(cur, 9, pres.text + arrow, { bold: true, align: 'center', bg: '#F3F6FA', size: 10, fmt: '@',
            color: arrow === ' ↑' ? SWIM_TC.good : (arrow === ' ↓' ? SWIM_TC.bad : SWIM_COLORS.dim) });
        }
        g.set(cur, 10, measure, { wrap: true, size: 8, color: SWIM_COLORS.dim, fmt: '@', align: 'center' });
        g.set(cur, 11, '', {});
        g.merge(cur, 10, cur, 11);
        g.set(cur, 12, cue, { wrap: true, size: 8, color: SWIM_COLORS.text, fmt: '@' });
        for (c = 13; c <= 15; c++) g.set(cur, c, '', {});
        g.merge(cur, 12, cur, 15);
        g.exactHeights[cur] = Math.max(24, swimTextHeight_(it.text, pe ? 444 : 518, 9, false), cue ? swimTextHeight_(cue, 274, 8, false) : 0,
          measure ? swimTextHeight_(measure, 148, 8, false) : 0);
        cur++;
      });
    });
    if (cur > top)
      g.box(top, 1, cur - 1, W);
    if (e.auto) {
      full(cur, swimT_('🤖 = από τις μετρήσεις του προγράμματος, χωρίς επιβεβαίωση του προπονητή.'), { italic: true, color: SWIM_COLORS.dim, size: 8, fmt: '@' });
      cur++;
    }
    if (e.notes) {
      full(cur, e.notes, { wrap: true, color: SWIM_COLORS.title, bg: SWIM_COLORS.kpi, valign: 'top', fmt: '@' });
      g.exactHeights[cur] = swimSnapshotHeight_(e.notes);
      cur++;
    }
    swimKeepEnd_(L, 'eval', cur - 1, Math.min(cur - 1, top + 3));
    cur++;

    // Τα καρέ των λαθών: δύο ανά σειρά, κάθε σειρά σε μία σελίδα· από κάτω το σημείο και τι να διορθώσει. 2.16.0: με ενιαία λίστα
    // (πολλά σημεία) ή με εικόνες που δεν είναι 16:9 (όλες οι οθόνες μιας ομάδας) κάθε καρέ μόνο του σε μια σελίδα, όσο μεγάλο χωρά.
    var rightCol = swimColumnAt_(SWIM_PAIR.right).col, n = SWIM_IMAGE_ROWS;
    var sizes = {};
    ((L.race.tech && L.race.tech.snapshots) || []).forEach(function (s) { if (s.fileId) sizes[s.fileId] = s; });
    var alone = !opts.noFrames && (e.total > SWIM_EVAL_SHORT || e.frames.some(function (f) {
      var s = sizes[f.fileId];
      return s && s.w > 0 && s.h > 0 && Math.abs(s.w / s.h - 16 / 9) > 0.05;
    }));
    for (var q = 0; alone && q < e.frames.length; q++) {
      var f1 = e.frames[q], s1 = sizes[f1.fileId] || {};
      var capText = '✗ ' + (f1.n ? f1.n + '. ' : '') + f1.text, capH1 = Math.max(24, swimTextHeight_(capText, 1100, 10, true));
      var cueH1 = f1.cue ? swimTextHeight_('→ ' + f1.cue, 1100, 10, false) : 20;
      cur = swimKeep_(L, cur, 'evalFrames', true);
      if (q === 0) {
        g.set(cur, 1, swimT_('Τα λάθη στο βίντεο'), { bold: true, color: SWIM_COLORS.title, size: 10 });
        g.merge(cur, 1, cur, W);
        cur++;
      }
      var big1 = swimBigImage_(L, s1.w, s1.h, capH1 + cueH1 + 60);
      L.layout.images.push({ fileId: f1.fileId, row: cur, x: big1.x, offsetY: 4, width: big1.width, height: big1.height, fit: true });
      full(cur + big1.rows, capText, { bold: true, wrap: true, color: '#C62828', size: 10, fmt: '@' });
      g.exactHeights[cur + big1.rows] = capH1;
      full(cur + big1.rows + 1, f1.cue ? '→ ' + f1.cue : '', { wrap: true, color: SWIM_COLORS.text, size: 10, fmt: '@', valign: 'top' });
      g.exactHeights[cur + big1.rows + 1] = cueH1;
      swimKeepEnd_(L, 'evalFrames', cur + big1.rows + 1);
      cur = cur + big1.rows + 3;
    }
    for (var j = 0; !alone && !opts.noFrames && j < e.frames.length; j += 2) {
      cur = swimKeep_(L, cur, 'evalFrames', true);
      if (j === 0) {
        g.set(cur, 1, swimT_('Τα λάθη στο βίντεο'), { bold: true, color: SWIM_COLORS.title, size: 10 });
        g.merge(cur, 1, cur, W);
        cur++;
      }
      var pair = e.frames.slice(j, j + 2);
      pair.forEach(function (f, k) {
        L.layout.images.push({ fileId: f.fileId, row: cur, x: k === 0 ? 0 : SWIM_PAIR.right, width: SWIM_PAIR.width, height: SWIM_PAIR.imageHeight });
        var c1 = k === 0 ? 1 : rightCol, c2 = k === 0 ? rightCol - 1 : W;
        g.set(cur + n, c1, '✗ ' + (f.n ? f.n + '. ' : '') + f.text, { bold: true, wrap: true, color: '#C62828', size: 9, fmt: '@' });
        for (var cc = c1 + 1; cc <= c2; cc++) g.set(cur + n, cc, '', {});
        g.merge(cur + n, c1, cur + n, c2);
        g.set(cur + n + 1, c1, f.cue ? '→ ' + f.cue : '', { wrap: true, color: SWIM_COLORS.text, size: 9, fmt: '@', valign: 'top' });
        for (cc = c1 + 1; cc <= c2; cc++) g.set(cur + n + 1, cc, '', {});
        g.merge(cur + n + 1, c1, cur + n + 1, c2);
      });
      var capH = Math.max.apply(null, pair.map(function (f) { return swimTextHeight_('✗ ' + f.n + '. ' + f.text, 546, 9, true); }).concat([24]));
      var cueH = Math.max.apply(null, pair.map(function (f) { return f.cue ? swimTextHeight_('→ ' + f.cue, 546, 9, false) : 20; }));
      g.exactHeights[cur + n] = capH;
      g.exactHeights[cur + n + 1] = cueH;
      swimKeepEnd_(L, 'evalFrames', cur + n + 1);
      cur = cur + n + 3;
    }
  });

  // Η πρόοδος του αθλητή με κάθε φύλλο (οι αξιολογήσεις του, με την πιο πρόσφατη τελευταία).
  var history = L.extras && L.extras.evalHistory ? L.extras.evalHistory : null;
  if (history) {
    Object.keys(history).forEach(function (sheetId) {
      var rows = history[sheetId];
      if (!rows || rows.length < 2) return;
      cur = swimKeep_(L, cur, 'evalHistory');
      g.set(cur, 1, swimTF_('Πρόοδος: {0}', rows[0].title || sheetId), { bold: true, color: SWIM_COLORS.title, size: 10, fmt: '@' });
      g.merge(cur, 1, cur, W);
      cur++;
      g.headers(cur, [swimT_('Ημερομηνία'), swimT_('Προσπάθεια'), '', '', swimT_('Σύνολο'), swimT_('Βαθμολογήθηκαν'), swimT_('Επίπεδο'), swimT_('Χρόνος'),
        swimT_('Λάθη'), '', '', '', '', '', ''], 1);
      g.merge(cur, 2, cur, 4); g.merge(cur, 9, cur, 15);
      g.rowHeights[cur] = 24;
      var h0 = cur;
      cur++;
      rows.forEach(function (row) {
        g.set(cur, 1, row.date, { size: 9, fmt: '@', align: 'center' });
        g.set(cur, 2, swimL_(row.phase), { size: 9, fmt: '@' }); g.set(cur, 3, '', {}); g.set(cur, 4, '', {}); g.merge(cur, 2, cur, 4);
        g.set(cur, 5, row.scored ? row.good + '/' + row.total : String(row.errors), { size: 9, fmt: '@', align: 'center', bold: true });
        g.set(cur, 6, String(row.scoredCount), { size: 9, fmt: '@', align: 'center' });
        g.set(cur, 7, row.level !== null && row.level !== '' ? String(row.level) : '', { size: 9, fmt: '@', align: 'center' });
        g.set(cur, 8, row.levelValue !== null && row.levelValue !== '' ? String(row.levelValue) : '', { size: 9, fmt: '@', align: 'center' });
        g.set(cur, 9, row.errorText || '', { size: 8, fmt: '@', wrap: true, color: SWIM_COLORS.dim });
        for (var c = 10; c <= 15; c++) g.set(cur, c, '', {});
        g.merge(cur, 9, cur, 15);
        g.exactHeights[cur] = Math.max(22, swimTextHeight_(row.errorText || ' ', 518, 8, false));
        cur++;
      });
      g.box(h0, 1, cur - 1, W);
      swimKeepEnd_(L, 'evalHistory', cur - 1);
      cur++;
    });
  }
  return cur + 1;
}

var SWIM_EVALS_SHEET = 'Αξιολογήσεις τεχνικής';
var SWIM_EVALS_HEADERS = ['Ημερομηνία', 'Κωδικός αθλητή', 'Αθλητής', 'Φύλο', 'Στυλ', 'Φύλλο', 'Τίτλος φύλλου', 'Προσπάθεια', '✓', 'Βαθμολογήθηκαν',
  'Σημεία', 'Λάθη', '🤖', 'Επίπεδο', 'Χρόνος επιπέδου', 'Λάθη (σημεία)', 'Αγώνας / βίντεο', 'Αξιολόγηση'];

/** Το φύλλο των αξιολογήσεων στο spreadsheet των αναφορών (φτιάχνεται την πρώτη φορά). */
function swimEvalSheet_(ss) {
  var sheet = ss.getSheetByName(SWIM_EVALS_SHEET);
  if (!sheet) {
    sheet = ss.insertSheet(SWIM_EVALS_SHEET);
    sheet.getRange(1, 1, 1, SWIM_EVALS_HEADERS.length).setValues([SWIM_EVALS_HEADERS]).setFontWeight('bold');
    sheet.setFrozenRows(1);
  }
  return sheet;
}

/** Η ημερομηνία μιας αξιολόγησης (d/M/yyyy HH:mm) ως αριθμός για ταξινόμηση (0 όταν δεν διαβάζεται). */
function swimEvalDateKey_(text) {
  var m = /^(\d{1,2})\/(\d{1,2})\/(\d{4})(?:\s+(\d{1,2}):(\d{2}))?/.exec(String(text || ''));
  if (!m) return 0;
  return Number(m[3]) * 1e8 + Number(m[2]) * 1e6 + Number(m[1]) * 1e4 + Number(m[4] || 0) * 100 + Number(m[5] || 0);
}

/** Γράφει (ή ενημερώνει, με το id της) κάθε αξιολόγηση του αγώνα σε μία γραμμή του φύλλου των αξιολογήσεων. */
function swimSaveEvals_(ss, race) {
  var evals = swimTechEvalList_(race);
  if (!evals.length) return;
  var sheet = swimEvalSheet_(ss);
  var last = sheet.getLastRow();
  var ids = last > 1 ? sheet.getRange(2, SWIM_EVALS_HEADERS.length, last - 1, 1).getValues().map(function (r) { return String(r[0]); }) : [];
  evals.forEach(function (e) {
    var row = [e.date, race.athleteId || '', race.athlete || '', race.gender || '', race.style || '', e.sheet, e.title, e.phaseLabel,
      e.scored ? e.good : '', e.scoredCount, e.total, e.errors.length, e.auto,
      e.level && e.level.level !== null ? e.level.level : '', e.level && e.level.value !== null ? e.level.value : '',
      e.errors.map(function (x) { return (x.n ? x.n + '. ' : '') + x.text; }).join(' | '), race.id, e.id];
    var at = ids.indexOf(e.id);
    if (at >= 0) sheet.getRange(at + 2, 1, 1, row.length).setValues([row]);
    else {
      sheet.appendRow(row);
      ids.push(e.id);
    }
  });
}

/**
 * Η πρόοδος του αθλητή: οι αξιολογήσεις του (με τον κωδικό του, αλλιώς με το όνομα) με τα φύλλα αυτού του αγώνα, ανά φύλλο, από την
 * παλαιότερη στη νεότερη (οι 8 τελευταίες).
 */
function swimEvalHistory_(ss, race) {
  var sheet = ss.getSheetByName(SWIM_EVALS_SHEET);
  if (!sheet || sheet.getLastRow() < 2) return null;
  var wanted = {};
  swimTechEvalList_(race).forEach(function (e) { wanted[e.sheet] = true; });
  var id = String(race.athleteId || ''), name = String(race.athlete || '');
  if (!id && !name) return null;
  var values = sheet.getRange(2, 1, sheet.getLastRow() - 1, SWIM_EVALS_HEADERS.length).getValues();
  var out = {};
  values.forEach(function (r) {
    var sameAthlete = id ? String(r[1]) === id : String(r[2]) === name;
    if (!sameAthlete || !wanted[String(r[5])]) return;
    var list = out[String(r[5])] = out[String(r[5])] || [];
    list.push({ date: String(r[0]), title: String(r[6]), phase: String(r[7]), scored: r[8] !== '', good: r[8], scoredCount: r[9], total: r[10],
      errors: r[11], level: r[13], levelValue: r[14], errorText: String(r[15] || ''), key: swimEvalDateKey_(r[0]) });
  });
  Object.keys(out).forEach(function (k) {
    out[k].sort(function (a, b) { return a.key - b.key; });
    out[k] = out[k].slice(-8);
  });
  return out;
}

/** Ενότητα «Τεχνική ανάλυση» στο τέλος του report του αγώνα (μόνο αν υπάρχουν δεδομένα). */
function swimLayoutTech_(L, cur) {
  var race = L.race, g = L.g;
  var phases = swimTechPhases_(race);
  var snaps = swimTechSnapshotList_(race, phases);
  var loose = swimTechLooseAngles_(race);
  var hasNotes = !!(race.tech && race.tech.values && race.tech.values.notes);
  var hasEvals = swimTechEvalList_(race).length > 0;
  if (!phases.length && !snaps.length && !loose.length && !hasNotes && !hasEvals) { L.cur = cur; return; }
  // Ο τίτλος της ενότητας και οι σημειώσεις μένουν στην ίδια σελίδα με ό,τι ακολουθεί (πρώτος πίνακας ή στιγμιότυπο).
  var pending = true;
  var section = function (r) {
    pending = false;
    g.section(r, swimT_('Τεχνική ανάλυση εκκίνησης και στροφών'), L.LAST);
    return swimTechNotes_(L, r + 2, L.LAST);
  };
  var first = function () { return pending ? section : null; };
  var starts = phases.filter(function (p) { return p.kind === 'start'; });
  var turns = phases.filter(function (p) { return p.kind === 'turn'; });
  var t1 = starts.length ? swimTechTable_(L, starts, 'start', cur, swimT_('Εκκίνηση (χρόνοι από το σήμα)'), first()) : null;
  if (t1) cur = t1.next;
  var t2 = turns.length ? swimTechTable_(L, turns, 'turn', cur, swimT_('Στροφές (χρόνοι από την επαφή στον τοίχο)'), first()) : null;
  if (t2) cur = t2.next;
  cur = swimTechLooseTable_(L, cur, first());
  if (hasEvals) cur = swimTechEvals_(L, cur, L.LAST, first());
  if (snaps.length) {
    var head = first();
    cur = swimTechSnapshots_(L, snaps, cur, function (r) {
      if (head) r = head(r);
      g.set(r, 1, swimT_('Στιγμιότυπα και σχόλια'), { bold: true, color: SWIM_COLORS.title, size: 11 });
      g.merge(r, 1, r, L.LAST);
      return r + 1;
    });
  }
  if (pending) {
    cur = swimKeep_(L, cur, 'techNotes');
    cur = section(cur);
    swimKeepEnd_(L, 'techNotes', cur - 2);
  }
  L.cur = cur;
}

/**
 * Report τεχνικής ανάλυσης για βίντεο προπόνησης: προσπάθειες εκκίνησης ή στροφής, τιμές ανά προσπάθεια,
 * καλύτερη / μέσος όρος, γραφήματα, γωνίες και στιγμιότυπα με σχόλια.
 */
function swimBuildTechLayoutV1_(race, analysis, extras, paging) {
  var L = { g: new SwimGrid_(), race: race, analysis: analysis, extras: extras || {}, U: swimUnitLabel_(race), LAST: 15, WIDE: 15, paging: paging };
  var layout = { signature: '', grid: L.g, charts: [], images: [], inputs: { blocks: [] }, kpi: {}, technical: true, paging: paging };
  L.layout = layout;
  var g = L.g, W = 15;
  swimLayoutHeader_(L);
  g.set(1, 1, swimT_('TECHNICAL ANALYSIS · ΕΚΚΙΝΗΣΕΙΣ & ΣΤΡΟΦΕΣ'));
  g.set(2, 1, swimT_('Κ.Ο.Ε. · Τεχνική ανάλυση με Kinovea'));

  var phases = swimTechPhases_(race);
  var starts = phases.filter(function (p) { return p.kind === 'start'; });
  var turns = phases.filter(function (p) { return p.kind === 'turn'; });
  var pick = function (list, key, fn) {
    var v = list.map(function (p) { return swimNum_(p.values[key]); }).filter(function (x) { return x !== null; });
    if (!v.length) return '';
    if (fn === 'min') return swimV_(Math.min.apply(null, v));
    if (fn === 'max') return swimV_(Math.max.apply(null, v));
    return swimV_(v.reduce(function (a, b) { return a + b; }, 0) / v.length);
  };
  var U = L.U.replace('.', '').toUpperCase();
  var tiles = [
    { cap: swimT_('ΠΡΟΣΠΑΘΕΙΕΣ'), val: phases.length, fmt: SWIM_FMT.int, sub: swimTF_('{0} εκκινήσεις · {1} στροφές', starts.length, turns.length), accent: true },
    { cap: swimT_('ΚΑΛΥΤΕΡΟ 0-15') + U, val: pick(starts, 't15', 'min'), fmt: SWIM_FMT.time, sub: swimT_('εκκίνηση (s)') },
    { cap: swimT_('ΚΑΛΥΤΕΡΟ ΤΟΙΧΟΣ→15') + U, val: pick(turns, 'out15', 'min'), fmt: SWIM_FMT.time, sub: swimT_('στροφή (s)') },
    { cap: swimT_('ΧΡΟΝΟΣ ΣΤΡΟΦΗΣ'), val: pick(turns, 'turnTime', 'min'), fmt: SWIM_FMT.time, sub: swimT_('καλύτερος (s)') },
    { cap: swimT_('ΔΕΛΦΙΝΙΣΜΟΙ'), val: pick(phases, 'kicks', 'avg'), fmt: '0.0', sub: swimT_('μέσος όρος') },
    { cap: swimT_('ΣΥΧΝ. ΔΕΛΦΙΝΙΣΜΩΝ'), val: pick(phases, 'kickRate', 'avg'), fmt: SWIM_FMT.vel, sub: swimT_('δελφ./s (μ.ο.)') },
    { cap: swimT_('ΕΞΟΔΟΣ'), val: pick(phases, 'breakoutDist', 'avg'), fmt: SWIM_FMT.vel, sub: swimTF_('{0} από τον τοίχο (μ.ο.)', L.U) }
  ];
  // 2.16.0: το report προσαρμόζεται σε ό,τι έχει η ανάλυση: τα πλακίδια των τιμών που μετρήθηκαν και, όταν υπάρχουν, της αξιολόγησης
  // και των στιγμιοτύπων· μόνο αξιολόγηση με στιγμιότυπα (χωρίς χρόνους, αποστάσεις, ταχύτητες): ο τίτλος και τα πλακίδια της.
  var evalList = swimTechEvalList_(race);
  var snapCount = swimTechSnapshotList_(race, phases).length;
  var hasTimes = swimTechMetricsFor_(starts, 'start').length > 0 || swimTechMetricsFor_(turns, 'turn').length > 0;
  var measured = tiles.slice(1).filter(function (t) { return t.val !== '' && t.val !== null && t.val !== undefined; });
  var more = [];
  if (evalList.length) {
    var good = 0, scored = 0, errs = 0, best = null;
    evalList.forEach(function (e) {
      if (e.scored) { good += e.good; scored += e.scoredCount; }
      errs += e.errors.length;
      if (e.level && e.level.level !== null && e.level.level !== undefined && (best === null || e.level.level < best)) best = e.level.level;
    });
    more.push({ cap: swimT_('ΑΞΙΟΛΟΓΗΣΕΙΣ'), val: evalList.length, fmt: SWIM_FMT.int, sub: swimTF_('{0} σημεία βαθμολογήθηκαν', scored), accent: !hasTimes });
    if (scored) more.push({ cap: swimT_('ΣΩΣΤΑ (%)'), val: Math.round(100 * good / scored), fmt: SWIM_FMT.int, sub: swimTF_('{0} από {1}', good, scored) });
    more.push({ cap: swimT_('ΛΑΘΗ'), val: errs, fmt: SWIM_FMT.int, sub: swimT_('προς διόρθωση') });
    if (best !== null) more.push({ cap: swimT_('ΕΠΙΠΕΔΟ'), val: best, fmt: SWIM_FMT.int, sub: swimT_('1 = καλύτερο') });
  }
  if (snapCount) more.push({ cap: swimT_('ΣΤΙΓΜΙΟΤΥΠΑ'), val: snapCount, fmt: SWIM_FMT.int, sub: swimT_('με σχόλια') });
  if (!hasTimes && (evalList.length || snapCount)) {
    g.set(1, 1, swimT_('TECHNICAL ANALYSIS · ΑΞΙΟΛΟΓΗΣΗ ΤΕΧΝΙΚΗΣ'));
    tiles = (evalList.length ? [] : [tiles[0]]).concat(more);
  } else {
    tiles = [tiles[0]].concat(measured, more);
  }
  tiles = tiles.slice(0, 7);
  while (tiles.length < 7) tiles.push({ cap: '', val: '', fmt: SWIM_FMT.int, sub: '' });
  var tileValues = [];
  tiles.forEach(function (t, i) {
    var c = 1 + 2 * i, bg = t.accent ? SWIM_COLORS.kpiDak : SWIM_COLORS.kpi;
    g.set(8, c, t.cap, { bold: true, size: 8, color: SWIM_COLORS.dim, bg: bg, align: 'center', wrap: true }); g.set(8, c + 1, '', { bg: bg }); g.merge(8, c, 8, c + 1);
    g.set(9, c, '', { bold: true, size: 20, color: t.accent ? SWIM_COLORS.dakText : SWIM_COLORS.title, bg: bg, align: 'center', fmt: t.fmt });
    g.set(9, c + 1, '', { bg: bg }); g.merge(9, c, 9, c + 1);
    g.set(10, c, t.sub, { size: 8, color: SWIM_COLORS.dim, bg: bg, align: 'center', wrap: true }); g.set(10, c + 1, '', { bg: bg }); g.merge(10, c, 10, c + 1);
    tileValues.push(t.val === null || t.val === undefined ? '' : t.val, '');
  });
  layout.inputs.blocks.push({ r: 9, c: 1, values: [tileValues.slice(0, 14)] });
  g.rowHeights[8] = 18; g.rowHeights[9] = 34; g.rowHeights[10] = 28;

  var cur = swimTechNotes_(L, 12, W);
  var t1 = null, t2 = null;
  var sectionWriter = function (title) { return function (r) { g.section(r, title, W); return r + 1; }; };
  if (starts.length) {
    t1 = swimTechTable_(L, starts, 'start', cur, swimT_('Τιμές ανά προσπάθεια (χρόνοι από το σήμα)'), sectionWriter(swimT_('Εκκινήσεις')));
    if (t1) cur = t1.next;
  }
  if (turns.length) {
    t2 = swimTechTable_(L, turns, 'turn', cur, swimT_('Τιμές ανά προσπάθεια (χρόνοι από την επαφή στον τοίχο)'), sectionWriter(swimT_('Στροφές')));
    if (t2) cur = t2.next;
  }
  cur = swimTechLooseTable_(L, cur);
  // 2.13.0: οι αξιολογήσεις τεχνικής (φύλλα κριτηρίων) μετά τους πίνακες τιμών.
  cur = swimTechEvals_(L, cur, W, sectionWriter(swimT_('Αξιολόγηση τεχνικής')));

  // Γραφήματα: μικροί βοηθητικοί πίνακες (γραμμές οι προσπάθειες, τύποι προς τους πίνακες τιμών), τρεις ανά σειρά·
  // κάθε σειρά σε μία σελίδα, η πρώτη μαζί με τον τίτλο.
  var slots = [1, 6, 11], slot = 0, stripTop = cur + 1, stripBottom = cur;
  var helpersStarted = false;
  var helper = function (t, keys, names, title) {
    if (!t) return null;
    var cols = [];
    keys.forEach(function (k, i) {
      var li = t.lines.map(function (x) { return x.key; }).indexOf(k);
      if (li >= 0) cols.push({ li: li, name: names[i], fmt: t.lines[li].fmt });
    });
    if (!cols.length) return null;
    if (!helpersStarted) {
      cur = swimKeep_(L, cur, 'chartData');
      g.set(cur, 1, swimT_('Δεδομένα των γραφημάτων (από τους πίνακες πιο πάνω)'), { italic: true, color: SWIM_COLORS.dim, size: 9 });
      g.merge(cur, 1, cur, W);
      stripTop = cur + 1;
      stripBottom = cur;
      helpersStarted = true;
    } else if (slot === slots.length) {
      swimKeepEnd_(L, 'chartData', stripBottom);
      slot = 0;
      stripTop = swimKeep_(L, stripBottom + 2, 'chartData');
    }
    var c0 = slots[slot++], top = stripTop;
    g.set(top, c0, title, { bold: true, color: SWIM_COLORS.title, size: 9 });
    g.merge(top, c0, top, c0 + 3);
    g.headers(top + 1, [swimT_('Προσπάθεια')].concat(cols.map(function (x) { return x.name; })), c0);
    var rr = top + 2;
    t.tables.forEach(function (tbl) {
      for (var j = 0; j < tbl.cols; j++) {
        var src = swimColLetter_(tbl.c0 + j);
        g.set(rr, c0, swimPhaseTitle_(tbl.phases[j], race), swimF_('@', 'label'));
        cols.forEach(function (x, i) {
          var a = src + (tbl.first + x.li);
          g.set(rr, c0 + 1 + i, '=IF(' + a + '="","",' + a + ')', swimF_(x.fmt, 'formula'));
        });
        rr++;
      }
    });
    var h = { first: top + 2, last: rr - 1, ncols: cols.length, c0: c0 };
    g.box(top + 1, c0, h.last, c0 + cols.length);
    stripBottom = Math.max(stripBottom, h.last);
    return h;
  };
  var specs = [];
  var h1 = helper(t1, ['t5', 't10', 't15'], ['5' + L.U, '10' + L.U, '15' + L.U], swimT_('Εκκινήσεις: χρόνοι από το σήμα'));
  if (h1) specs.push({ h: h1, title: swimTF_('Εκκινήσεις: χρόνοι στα 5 / 10 / 15{0} (s)', L.U) });
  var h2 = helper(t2, ['out5', 'out10', 'out15'], ['+5' + L.U, '+10' + L.U, '+15' + L.U], swimT_('Στροφές: χρόνοι από την επαφή'));
  if (h2) specs.push({ h: h2, title: swimTF_('Στροφές: τοίχος → +5 / +10 / +15{0} (s)', L.U) });
  var h3 = helper(t1, ['kicks', 'breakoutDist'], [swimT_('Δελφινισμοί'), swimTF_('Έξοδος ({0})', L.U)], swimT_('Εκκινήσεις: υποβρύχια φάση'));
  if (h3) specs.push({ h: h3, title: swimT_('Εκκινήσεις: δελφινισμοί και απόσταση εξόδου'), combo: true });
  var h4 = helper(t2, ['kicks', 'breakoutDist'], [swimT_('Δελφινισμοί'), swimTF_('Έξοδος ({0})', L.U)], swimT_('Στροφές: υποβρύχια φάση'));
  if (h4) specs.push({ h: h4, title: swimT_('Στροφές: δελφινισμοί και απόσταση εξόδου'), combo: true });
  var h5 = helper(t2, ['turnTime', 'contact', 'rotation'], [swimT_('Χρόνος στροφής'), swimT_('Επαφή'), swimT_('Περιστροφή')], swimT_('Στροφές: φάσεις της στροφής'));
  if (h5) specs.push({ h: h5, title: swimT_('Στροφές: χρόνος στροφής, επαφή και περιστροφή (s)') });
  // 2.16.0: η ταχύτητα ανά τμήμα 0–5–10–15 (σταθερή κάμερα με βαθμονόμηση ή τα σημάδια T).
  var h6 = helper(t1, ['v0_5', 'v5_10', 'v10_15'], ['0–5' + L.U, '5–10' + L.U, '10–15' + L.U], swimT_('Εκκινήσεις: ταχύτητα ανά τμήμα'));
  if (h6) specs.push({ h: h6, title: swimT_('Εκκινήσεις: ταχύτητα ανά τμήμα 0–5–10–15 (m/s)'), vTitle: 'm/s' });
  var h7 = helper(t2, ['v0_5', 'v5_10', 'v10_15'], ['+0–5' + L.U, '+5–10' + L.U, '+10–15' + L.U], swimT_('Στροφές: ταχύτητα ανά τμήμα'));
  if (h7) specs.push({ h: h7, title: swimT_('Στροφές: ταχύτητα ανά τμήμα τοίχος → +5 → +10 → +15 (m/s)'), vTitle: 'm/s' });
  if (helpersStarted) {
    swimKeepEnd_(L, 'chartData', stripBottom);
    cur = stripBottom + 2;
  }
  if (specs.length) {
    cur = swimPlaceCharts_(L, specs.map(function (sp) {
      var h = sp.h, lab = swimColLetter_(h.c0), v0 = swimColLetter_(h.c0 + 1), v1 = swimColLetter_(h.c0 + h.ncols);
      var spec = { type: sp.combo && h.ncols > 1 ? 'combo' : 'column', title: sp.title,
        ranges: [lab + h.first + ':' + lab + h.last, v0 + h.first + ':' + v1 + h.last],
        colors: [SWIM_COLORS.athlete, SWIM_COLORS.sr, SWIM_COLORS.dak], vTitle: sp.vTitle || (sp.combo ? swimT_('δελφινισμοί') : 's') };
      if (spec.type === 'combo') { spec.seriesTypes = ['bars', 'line']; spec.secondAxis = [1]; spec.v2Title = L.U; }
      return spec;
    }), cur, W);
  }

  var snaps = swimTechSnapshotList_(race, phases);
  if (snaps.length) cur = swimTechSnapshots_(L, snaps, cur, sectionWriter(swimT_('Στιγμιότυπα και σχόλια')));
  layout.lastRow = Math.max(cur + 2, g.maxRow + 1);
  layout.lastCol = W;
  layout.T0 = null;
  layout.kpi.finalTime = null;
  return layout;
}

// ---------------------------------------------------------------------------------------------
// 2.17.0: η τεχνική ανάλυση της προπόνησης σε νέα μορφή (όλα τα νούμερα και η ταχύτητα στην πρώτη σελίδα, η αξιολόγηση, οι
// φάσεις δίπλα-δίπλα, τα λάθη) και η σύγκριση με προηγούμενη ανάλυση του ίδιου αθλητή και με elite (τελικός ή elite ανάλυση
// τεχνικής), μαζί ή χωριστά.
// ---------------------------------------------------------------------------------------------

/** Τα χρώματα της σύγκρισης, όπως στα γραφήματα: προηγούμενη γκρι-μπλε, σήμερα πορτοκαλί, elite κυανό. Δ: πράσινο / κόκκινο / γκρι. */
var SWIM_TC = {
  prev: '#8CA0B6', now: '#F2A900', elite: '#00A8DB',
  prevText: '#4F6276', nowText: '#8A5A00', eliteText: '#00739A',
  prevBg: '#EEF2F6', nowBg: '#FFF4D6', eliteBg: '#E3F5FB',
  goodBg: '#E3F6EC', good: '#1B7F4B', badBg: '#FDE8E8', bad: '#C62828', naBg: '#EEF1F4', na: '#6B7785'
};

/** Οι γραμμές του πίνακα «Όλα τα νούμερα» ανά είδος, σε ομάδες (φάσεις)· @angles: οι γωνίες που μετρήθηκαν. */
var SWIM_TECH_ROWS = {
  turn: [
    { group: 'Προσέγγιση', keys: ['in5', 'vApproach', 'lastStrokeGap', 'lastStrokeDist'] },
    { group: 'Στροφή', keys: ['rotation', 'contact', 'turnTime', '@angles'] },
    { group: 'Υποβρύχια φάση', keys: ['underwater', 'kicks', 'kickRate', 'kickDist', 'uwVel', 'breakoutTime', 'breakoutDist'] },
    { group: 'Μετά την έξοδο', keys: ['firstStroke', 'bo15Vel'] },
    { group: 'Χρόνοι από τον τοίχο', keys: ['out5', 'out10', 'out15', 'inOut5', 'inOut10', 'inOut15'] },
    { group: 'Ταχύτητα ανά 5', keys: ['v0_5', 'v5_10', 'v10_15'] }
  ],
  start: [
    { group: 'Βατήρας', keys: ['reaction', 'handsOff', 'backFoot', 'blockTime', 'blockPhase', '@angles'] },
    { group: 'Πτήση και είσοδος', keys: ['flight', 'entryTime', 'entryDist', 'sigEntryVel'] },
    { group: 'Υποβρύχια φάση', keys: ['underwater', 'kicks', 'kickRate', 'kickDist', 'uwVel', 'pushVel', 'breakoutTime', 'breakoutDist'] },
    { group: 'Μετά την έξοδο', keys: ['firstStroke', 'bo15Vel'] },
    { group: 'Χρόνοι από το σήμα', keys: ['t5', 't10', 't15'] },
    { group: 'Ταχύτητα ανά 5', keys: ['v0_5', 'v5_10', 'v10_15'] }
  ]
};

/** Τιμές που υπολογίζονται από άλλες (ίδιος υπολογισμός για σήμερα, την προηγούμενη και το elite). */
var SWIM_TECH_DERIVED = {
  vApproach: { label: 'Ταχύτητα προσέγγισης (-5 → τοίχος)', unit: 'v', best: 'max', kind: 'turn' }
};

/** Ο ορισμός μιας τιμής για το είδος της φάσης (το uwVel έχει άλλη ετικέτα στην εκκίνηση και άλλη στη στροφή). */
function swimTcMetric_(key, kind) {
  if (SWIM_TECH_DERIVED[key]) return SWIM_TECH_DERIVED[key];
  for (var i = 0; i < SWIM_TECH_METRICS.length; i++) {
    var m = SWIM_TECH_METRICS[i];
    if (m.key === key && (m.kind === kind || m.kind === 'both')) return m;
  }
  return null;
}

/** Κείμενο αριθμού στη γλώσσα του report (κόμμα στα ελληνικά). */
function swimTcStr_(v, digits) {
  if (v === null || v === undefined || !isFinite(v)) return '—';
  var s = (Math.round(v * Math.pow(10, digits)) / Math.pow(10, digits)).toFixed(digits);
  if (s === '-0' || /^-0\.0+$/.test(s)) s = s.substring(1);
  return SWIM_LANG_ === 'en' ? s : s.replace('.', ',');
}

/**
 * Τα δεκαδικά μιας τιμής στο report: 2 για χρόνους και ταχύτητες, 1 για αποστάσεις, 0 για γωνίες και πλήθος· η απόσταση ανά
 * δελφινισμό με 2 (0,96 μ.).
 */
function swimTcDigits_(unit, key) {
  if (key === 'kickDist') return 2;
  return unit === 'n' || unit === 'a' ? 0 : (unit === 'd' ? 1 : 2);
}

/** Ένα πλήθος (οι δελφινισμοί) ως μέσος όρος προσπαθειών μπορεί να μην είναι ακέραιο (5,3): τότε με ένα δεκαδικό, αλλιώς ακέραιο. */
function swimTcCountDigits_(values) {
  return (values || []).some(function (v) {
    return v !== null && v !== undefined && isFinite(v) && Math.abs(v - Math.round(v)) > 0.049;
  }) ? 1 : 0;
}

/** Η μορφή αριθμού ενός κελιού με d δεκαδικά (και η μορφή του Δ με πρόσημο). */
function swimTcFmtDigits_(d, delta) {
  var base = d === 0 ? '0' : '0.' + new Array(d + 1).join('0');
  return delta ? '+' + base + ';-' + base + ';' + base : base;
}

function swimTcFormat_(unit, delta) {
  return swimTcFmtDigits_(swimTcDigits_(unit), delta);
}

/** Ο χρόνος ενός στιγμιότυπου στη λεζάντα: "t = −1,12 s" (κόμμα στα ελληνικά). */
function swimTcTime_(t) {
  if (t === null || t === undefined || !isFinite(t)) return '';
  var s = swimTcStr_(Math.abs(t), 2);
  return 't = ' + (Math.round(t * 100) < 0 ? '−' : '') + s + ' s';
}

/** "10.10.2026", "10/10/2026", "2026-10-10" → "10/10" (για τις στήλες της σύγκρισης). */
function swimTcShortDate_(s) {
  var k = swimDateKey_(s);
  if (k === null) return '';
  var d = k % 100, m = Math.floor(k / 100) % 100;
  return (d < 10 ? '0' : '') + d + '/' + (m < 10 ? '0' : '') + m;
}

/** Ο μέσος όρος κάθε τιμής (και κάθε γωνίας) στις φάσεις ενός είδους: { n, values: { key: μ.ό. }, best: { key: καλύτερη } }. */
function swimTechMeans_(phases, kind) {
  var list = phases.filter(function (p) { return p.kind === kind; });
  // 2.27.0: οι εκκινήσεις με την είσοδο του κεφαλιού (Kinovea 2.41.0)· με των χεριών, πριν από αυτό.
  var out = { n: list.length, values: {}, best: {}, entryHead: list.length > 0 && list.every(function (p) { return p.entryHead === true; }) };
  var keys = {};
  list.forEach(function (p) {
    Object.keys(p.values || {}).forEach(function (k) { keys[k] = true; });
    (p.angles || []).forEach(function (a) { keys['angle:' + a.name] = true; });
  });
  Object.keys(keys).forEach(function (k) {
    var vals = list.map(function (p) {
      if (k.indexOf('angle:') === 0) {
        var a = (p.angles || []).filter(function (x) { return 'angle:' + x.name === k; })[0];
        return a ? swimNum_(a.deg) : null;
      }
      return swimNum_((p.values || {})[k]);
    }).filter(function (x) { return x !== null && isFinite(x); });
    if (!vals.length) return;
    out.values[k] = vals.reduce(function (a, b) { return a + b; }, 0) / vals.length;
    var m = k.indexOf('angle:') === 0 ? null : swimTcMetric_(k, kind);
    if (m && m.best === 'min') out.best[k] = Math.min.apply(null, vals);
    else if (m && m.best === 'max') out.best[k] = Math.max.apply(null, vals);
  });
  swimTechDerive_(out.values, kind, 1);
  return out;
}

/**
 * Οι τιμές που βγαίνουν από άλλες, για σήμερα, την προηγούμενη και το elite με τον ίδιο τρόπο: η ταχύτητα της προσέγγισης και οι
 * ταχύτητες ανά φάση του γραφήματος με elite (ως την έξοδο, από την έξοδο ως τα 15, όλο το τμήμα). k: μέτρα ανά μονάδα πισίνας.
 */
function swimTechDerive_(v, kind, k, mk) {
  var num = function (x) { return x !== null && x !== undefined && isFinite(x) ? Number(x) : null; };
  // (2.36.0) Η θέση του «15» (μονάδες πισίνας): στις γιάρδες με mark15 το σημάδι των 15 μ. (16.4yd), αλλιώς 15.
  var M = mk > 0 ? mk : 15;
  var div = function (a, b) { return a !== null && b !== null && b > 0 ? a / b : null; };
  var bd = num(v.breakoutDist), bt = num(v.breakoutTime);
  var t5 = num(kind === 'turn' ? v.out5 : v.t5), t10 = num(kind === 'turn' ? v.out10 : v.t10), t15x = num(kind === 'turn' ? v.out15 : v.t15);
  if (v.v0_5 === undefined && div(5 * k, t5) !== null) v.v0_5 = div(5 * k, t5);
  if (v.v5_10 === undefined && t5 !== null && t10 !== null && div(5 * k, t10 - t5) !== null) v.v5_10 = div(5 * k, t10 - t5);
  if (v.v10_15 === undefined && t10 !== null && t15x !== null && div((M - 10) * k, t15x - t10) !== null) v.v10_15 = div((M - 10) * k, t15x - t10);
  // 2.27.2: η έξοδος για τις ταχύτητες όπως στο Kinovea (ο κανόνας της εξόδου, swimSpeedsBreakout_): τα τμήματα ως την έξοδο και από
  // αυτή ως τα 15 (+15) δίνουν μαζί όλο το τμήμα. Ως το 2.27.1 το «τοίχος → έξοδος» της στροφής από την έξοδο που μετρήθηκε, ενώ το
  // «έξοδος → +15» του Kinovea από αυτή του κανόνα: γρηγορότερο από του πάνελ, του PDF και του βίντεο όπου ο κανόνας την έφερε πιο κοντά.
  var b15 = num(v.bo15Vel);
  if (kind === 'turn') {
    var in5 = num(v.in5), o15 = num(v.out15);
    var bs = swimSpeedsBreakout_(bd, b15, bt, o15, k, M);
    if (v.vApproach === undefined && div(5 * k, in5) !== null) v.vApproach = div(5 * k, in5);
    v.segOut = bs !== null ? div(bs * k, bt) : null;
    v.seg15 = b15 !== null ? b15 : (bd !== null && o15 !== null && bt !== null ? div((M - bd) * k, o15 - bt) : null);
    v.segAll = div(M * k, o15);
  } else {
    var block = num(v.blockTime), t15 = num(v.t15);
    var bs0 = swimSpeedsBreakout_(bd, b15, bt, t15, k, M);
    v.segOut = num(v.pushVel) !== null ? num(v.pushVel) : (bs0 !== null && bt !== null && block !== null ? div(bs0 * k, bt - block) : null);
    v.seg15 = b15 !== null ? b15 : (bd !== null && t15 !== null && bt !== null ? div((M - bd) * k, t15 - bt) : null);
    v.segAll = t15 !== null && block !== null ? div(M * k, t15 - block) : null;
  }
  ['segOut', 'seg15', 'segAll'].forEach(function (key) { if (v[key] === null) delete v[key]; });
  return v;
}

/**
 * 2.27.2: Πού είναι η έξοδος για τις ταχύτητες (μονάδες πισίνας από τον τοίχο), όπως στο Kinovea: ο κανόνας της εξόδου του Kinovea
 * (2.38.6, ξανά στο 2.41.2: από την έξοδο ως τα 15, +15 μετά από τοίχο, όχι πιο αργά από την κολύμβηση μετά) τη φέρνει πιο κοντά για τις
 * ταχύτητες, ενώ η απόσταση που στέλνει και γράφεται είναι αυτή που μετρήθηκε. Η έξοδος των ταχυτήτων είναι εκεί που η ταχύτητα
 * έξοδος → 15 του Kinovea (v15, m/s) δίνει τον χρόνο από την έξοδο (bt) ως τα 15 (t15, από την ίδια αρχή): ίδια με αυτή που μετρήθηκε
 * όταν ο κανόνας δεν την άλλαξε (ως τις στρογγυλοποιήσεις), πιο κοντά όταν την άλλαξε. bd: αυτή που μετρήθηκε· k: μέτρα ανά μονάδα.
 * Αυτή που μετρήθηκε όταν κάτι λείπει (μια ανάλυση πριν από το Kinovea 2.35.0 ή χωρίς ταχύτητα ως τα 15).
 */
function swimSpeedsBreakout_(bd, v15, bt, t15, k, mk) {
  var num = function (x) { return x !== null && x !== undefined && isFinite(x) ? Number(x) : null; };
  bd = num(bd); v15 = num(v15); bt = num(bt); t15 = num(t15); k = num(k);
  if (bd === null || v15 === null || bt === null || t15 === null || k === null || !(v15 > 0) || !(t15 > bt) || !(k > 0)) return bd;
  // (2.36.0) Στις γιάρδες με mark15 ως το σημάδι των 15 μ. (mk = 16.4yd).
  var d = (mk > 0 ? mk : 15) - v15 * (t15 - bt) / k;
  // Μόνο πιο κοντά (ο κανόνας δεν την πάει ποτέ πιο μακριά), πέρα από τις στρογγυλοποιήσεις των τιμών (3 δεκαδικά).
  return d > 0 && d < bd - 0.01 ? d : bd;
}

/** Τιμές του Kinovea για το elite (τελικός): μόνο αριθμοί. */
function swimTechCleanValues_(o) {
  var out = {};
  if (!o || typeof o !== 'object') return out;
  Object.keys(o).forEach(function (k) { var n = swimNum_(o[k]); if (n !== null) out[k] = n; });
  return out;
}

/** Ίδια ρύθμιση για σύγκριση: ίδιο στυλ και ίδια πισίνα. */
function swimTechSameSetup_(a, b) {
  return a.style === b.style && Number(a.pool) === Number(b.pool) && (a.poolUnit || 'm') === (b.poolUnit || 'm');
}

/** Μια ανάλυση του Sheet για σύγκριση: οι μέσοι όροι ανά είδος, τα στιγμιότυπα και οι αξιολογήσεις της. */
function swimTechSide_(r, id, type) {
  var phases = swimTechPhases_(r);
  var turn = swimTechMeans_(phases, 'turn'), start = swimTechMeans_(phases, 'start');
  var byId = {};
  phases.forEach(function (p) { byId[p.id] = p; });
  var snaps = ((r.tech && r.tech.snapshots) || []).filter(function (s) {
    return s.fileId && String(s.event || '').indexOf('eval:') !== 0;
  }).map(function (s) { return { fileId: s.fileId, t: swimNum_(s.t), event: String(s.event || ''), stage: String(s.stage || ''),
    kind: byId[s.phase] ? byId[s.phase].kind : '', comment: String(s.comment || ''), w: s.w, h: s.h }; });
  return { type: type, id: id, label: swimTcShortDate_(r.date) || r.date || '', date: r.date || '', athlete: r.athlete || '',
    values: { turn: turn.values, start: start.values }, n: { turn: turn.n, start: start.n }, snapshots: snaps, evals: swimTechEvalList_(r),
    style: r.style, pool: r.pool, entryHead: start.entryHead };
}

/**
 * Οι αναλύσεις τεχνικής του αθλητή στο ίδιο στυλ και την ίδια πισίνα (για τη σύγκριση), η πιο πρόσφατη πρώτη:
 * [{ id, label, date, key, turns, starts, turn15, start15 }].
 */
function swimTechAnalysesFor_(query) {
  var q = query || {};
  var index = swimIndexSheet_(swimReportsSpreadsheet_());
  var last = index.getLastRow();
  var out = [];
  if (last < 2) return out;
  var athleteId = String(q.athleteId === undefined || q.athleteId === null ? '' : q.athleteId).trim();
  var athlete = swimNormText_(q.athlete);
  if (!athleteId && !athlete) return out;
  var want = swimNormalizeRace_({ kind: 'training', style: q.style, pool: q.pool, poolUnit: q.poolUnit, checkpoints: [] });
  var eventLabel = swimIndexEventLabel_(want);
  var data = index.getRange(2, 1, last - 1, SWIM_IDX.sheetId).getValues();
  data.forEach(function (row, i) {
    var id = String(row[SWIM_IDX.id]);
    if (!id || id === String(q.raceId || '')) return;
    if (athleteId ? String(row[3]).trim() !== athleteId : swimNormText_(row[2]) !== athlete) return;
    if (String(row[4]) !== eventLabel) return;
    var r;
    try { r = swimNormalizeRace_(JSON.parse(swimIndexText_(index.getRange(i + 2, SWIM_IDX.json + 1).getValue()))); } catch (e) { return; }
    if (r.kind !== 'training' || !swimTechSameSetup_(r, want)) return;
    var phases = swimTechPhases_(r);
    var tm = swimTechMeans_(phases, 'turn'), sm = swimTechMeans_(phases, 'start');
    if (!tm.n && !sm.n) return;
    var parts = [r.date || '', tm.n ? swimTF_('{0} στροφές', tm.n) : '', sm.n ? swimTF_('{0} εκκινήσεις', sm.n) : ''];
    out.push({ id: id, label: parts.filter(function (x) { return x; }).join(' · '), date: r.date || '', key: swimDateKey_(r.date) || 0,
      turns: tm.n, starts: sm.n, turn15: tm.values.inOut15 !== undefined ? tm.values.inOut15 : (tm.values.out15 !== undefined ? tm.values.out15 : null),
      start15: sm.values.t15 !== undefined ? sm.values.t15 : null });
  });
  out.sort(function (a, b) { return b.key - a.key; });
  return out;
}

/** "auto": η πιο πρόσφατη ανάλυση πριν από αυτήν· "best": η καλύτερη (−5 → +15 στις στροφές, 15 μ. στις εκκινήσεις). */
function swimTechAutoPrev_(race, mode) {
  var list = swimTechAnalysesFor_({ athleteId: race.athleteId, athlete: race.athlete, style: race.style, pool: race.pool,
    poolUnit: race.poolUnit, raceId: race.id });
  var phases = swimTechPhases_(race);
  var turns = phases.some(function (p) { return p.kind === 'turn'; });
  var day = swimDateKey_(race.date);
  var fit = list.filter(function (a) {
    if (turns ? !a.turns : !a.starts) return false;
    return day === null || !a.key || a.key <= day;
  });
  if (!fit.length) return '';
  if (mode !== 'best') return fit[0].id;
  var score = function (a) { var v = turns ? a.turn15 : a.start15; return v === null || v === undefined ? 1e9 : v; };
  fit.sort(function (a, b) { return score(a) - score(b); });
  return fit[0].id;
}

var SWIM_TECH_ELITE_SHEET = 'Elite τεχνική';
var SWIM_TECH_ELITE_HEADERS = ['Race ID', 'Όνομα', 'Στυλ', 'Πισίνα', 'Φύλο', 'Στροφές', 'Εκκινήσεις', 'Ημερομηνία', 'Ενημέρωση'];

function swimTechEliteSheet_(ss) {
  var sh = ss.getSheetByName(SWIM_TECH_ELITE_SHEET);
  if (sh) return sh;
  sh = ss.insertSheet(SWIM_TECH_ELITE_SHEET);
  sh.getRange(1, 1, 1, SWIM_TECH_ELITE_HEADERS.length).setValues([SWIM_TECH_ELITE_HEADERS]).setFontWeight('bold').setBackground(SWIM_COLORS.header);
  sh.setFrozenRows(1);
  return sh;
}

/** Οι elite αναλύσεις τεχνικής (φύλλο «Elite τεχνική»): [{ id, label, style, pool, gender, turns, starts, date }]. */
function swimTechElites_(style) {
  var ss = swimReportsSpreadsheet_();
  var sh = ss.getSheetByName(SWIM_TECH_ELITE_SHEET);
  if (!sh || sh.getLastRow() < 2) return [];
  var want = style ? swimStyleCode_(style) || style : '';
  return sh.getRange(2, 1, sh.getLastRow() - 1, SWIM_TECH_ELITE_HEADERS.length).getValues().map(function (r) {
    return { id: String(r[0] || '').trim(), label: String(r[1] || '').trim(), style: swimStyleCode_(r[2]) || String(r[2] || ''),
      pool: swimNum_(r[3]), gender: String(r[4] || ''), turns: swimNum_(r[5]) || 0, starts: swimNum_(r[6]) || 0, date: String(r[7] || '') };
  }).filter(function (e) { return e.id && (!want || e.style === want); });
}

/** «Ως elite αναφορά…» μιας ανάλυσης τεχνικής: μία γραμμή στο «Elite τεχνική» (η ίδια ανάλυση ξανά: ενημέρωση). */
function swimSaveTechElite_(req) {
  var id = String(req.raceId || '').trim();
  if (!id) throw new Error(swimT_('Λείπει το id της ανάλυσης.'));
  var stored = swimStoredRace_(id);
  if (!stored) throw new Error(swimT_('Η ανάλυση δεν είναι ακόμη στο Google Sheet: στείλε την πρώτα.'));
  var r = swimNormalizeRace_(stored.race);
  if (r.kind !== 'training') throw new Error(swimT_('Μόνο μια ανάλυση τεχνικής (προπόνηση) γίνεται elite αναφορά τεχνικής.'));
  var phases = swimTechPhases_(r);
  var turns = phases.filter(function (p) { return p.kind === 'turn'; }).length, starts = phases.filter(function (p) { return p.kind === 'start'; }).length;
  var name = String(req.name || '').trim() || [r.athlete, r.date].filter(function (x) { return x; }).join(' · ');
  var sh = swimTechEliteSheet_(swimReportsSpreadsheet_());
  var row = [id, name, SWIM_STYLE_LABELS[r.style] || r.style, r.pool, r.gender || '', turns, starts, r.date || '',
    Utilities.formatDate(new Date(), Session.getScriptTimeZone(), 'dd/MM/yyyy HH:mm')];
  var last = sh.getLastRow(), at = 0;
  if (last >= 2) {
    var ids = sh.getRange(2, 1, last - 1, 1).getValues();
    for (var i = 0; i < ids.length; i++) if (String(ids[i][0]).trim() === id) { at = i + 2; break; }
  }
  sh.getRange(at || last + 1, 1, 1, row.length).setValues([row]);
  return { ok: true, version: SWIM_VERSION, id: id, name: name, sheet: SWIM_TECH_ELITE_SHEET };
}

/**
 * Οι συγκρίσεις μιας ανάλυσης τεχνικής (για το report): η προηγούμενη του αθλητή (compare.techPrev: "auto", "best" ή Race ID) και
 * το elite (compare.techElite: { type: 'final', label, values: { turn, start }, gender, style, distance, pool } από το Kinovea, ή
 * { type: 'ref', id, label } μια elite ανάλυση τεχνικής του Sheet) και τα «Επίπεδα» του αγωνίσματος του elite.
 */
function swimTechCompare_(race) {
  var c = race.compare || {};
  var out = { prev: null, elite: null, levels: {} };
  try {
    var want = String(c.techPrev || '').trim();
    if (want) {
      var id = want === 'auto' || want === 'best' ? swimTechAutoPrev_(race, want) : want;
      if (id && id !== race.id) {
        var st = swimStoredRace_(id);
        if (st) {
          var pr = swimNormalizeRace_(st.race);
          if (pr.kind === 'training' && swimTechSameSetup_(pr, race)) out.prev = swimTechSide_(pr, id, 'prev');
        }
      }
    }
  } catch (e) { out.prev = null; }
  try {
    var e = c.techElite;
    if (e && typeof e === 'object') {
      if (String(e.type) === 'ref' && e.id) {
        var se = swimStoredRace_(String(e.id));
        if (se) {
          var er = swimNormalizeRace_(se.race);
          if (er.kind === 'training' && er.style === race.style && String(e.id) !== race.id) {
            out.elite = swimTechSide_(er, String(e.id), 'ref');
            out.elite.label = String(e.label || '').trim() || out.elite.athlete || 'Elite';
          }
        }
      } else if (e.values && typeof e.values === 'object') {
        var vt = swimTechCleanValues_(e.values.turn), vs = swimTechCleanValues_(e.values.start);
        swimTechDerive_(vt, 'turn', 1);
        swimTechDerive_(vs, 'start', 1);
        out.elite = { type: 'final', id: String(e.id || ''), label: String(e.label || 'Elite'), date: '', values: { turn: vt, start: vs },
          n: { turn: Object.keys(vt).length ? 1 : 0, start: Object.keys(vs).length ? 1 : 0 }, snapshots: [], evals: [] };
      }
      if (out.elite && Number(e.distance) > 0) {
        var ev = { gender: e.gender || race.gender, style: e.style || race.style, distance: Number(e.distance), pool: Number(e.pool) || 50,
          poolUnit: 'm', relay: false };
        var b = swimBenchmarksFor_(ev, swimBenchmarks_());
        if (b) out.levels = { turn: b.turn || null, start: b.start || null, label: ev.distance + swimUnitLabel_({ poolUnit: 'm' }) + ' ' +
          (swimStyleName_(ev.style) || ev.style) + (ev.pool ? ' · ' + swimTF_('πισίνα {0} μ.', ev.pool) : '') };
      }
    }
  } catch (e2) { out.elite = null; }
  // 2.27.0: η είσοδος του κεφαλιού (Kinovea 2.41.0) συγκρίνεται μόνο με είσοδο κεφαλιού, των χεριών μόνο με των χεριών: σε μια
  // ανάλυση τεχνικής του άλλου είδους οι τιμές της εκκίνησης που εξαρτώνται από την είσοδο λείπουν (–).
  var nowHead = swimTechMeans_(swimTechPhases_(race), 'start').entryHead;
  [out.prev, out.elite && out.elite.type === 'ref' ? out.elite : null].forEach(function (s) {
    if (!s || !s.values || !s.values.start || s.entryHead === nowHead) return;
    ['entryTime', 'entryDist', 'flight', 'sigEntryVel', 'uwVel', 'underwater', 'kickDist'].forEach(function (k) { delete s.values.start[k]; });
  });
  return out;
}

/** Μόνο ό,τι αλλάζει τη δομή του report από τις συγκρίσεις (για την υπογραφή του φύλλου). */
function swimTechCompareSig_(cmp) {
  if (!cmp || (!cmp.prev && !cmp.elite)) return '';
  var side = function (s) {
    return s ? [s.type, s.id, s.label, JSON.stringify(s.values), s.snapshots.map(function (x) { return x.fileId + '@' + x.event; }).join(','),
      swimHash_(JSON.stringify(s.evals.map(function (e) { return [e.sheet, e.groups.map(function (g) { return g.items.map(function (it) { return it.value; }); })]; })))].join('|') : '';
  };
  return swimHash_([side(cmp.prev), side(cmp.elite), JSON.stringify(cmp.levels || {})].join('#'));
}

// ----------------------------------------------------------------------------- the layout pieces

/** Στήλες του πίνακα «Όλα τα νούμερα» ανάλογα με τις συγκρίσεις (οι τιμές σε συνεχόμενες στήλες: ένα μπλοκ ανά γραμμή). */
function swimTcColumns_(hasPrev, hasElite) {
  if (hasPrev && hasElite) return { group: [1, 2], label: [3, 10], cols: ['now', 'prev', 'dPrev', 'elite', 'dElite'], c0: 11 };
  if (hasPrev) return { group: [1, 2], label: [3, 12], cols: ['now', 'prev', 'dPrev'], c0: 13 };
  if (hasElite) return { group: [1, 2], label: [3, 12], cols: ['now', 'elite', 'dElite'], c0: 13 };
  return { group: [1, 2], label: [3, 14], cols: ['now'], c0: 15 };
}

/** Το χρώμα του Δ: πράσινο καλύτερα, κόκκινο χειρότερα, γκρι χωρίς «καλύτερο» ή ίσο, κενό χωρίς τιμή. */
function swimTcDeltaStyle_(best, d) {
  if (d === null || d === undefined || !isFinite(d)) return 'x';
  if (Math.abs(d) < 1e-9 || !best) return 'n';
  return (best === 'min' ? d < 0 : d > 0) ? 'g' : 'r';
}

/** Δ στα δεκαδικά που φαίνονται (όπως οι τιμές: 3,06 − 3,14 = −0,08). */
function swimTcDelta_(a, b, digits) {
  if (a === null || a === undefined || b === null || b === undefined || !isFinite(a) || !isFinite(b)) return null;
  var f = Math.pow(10, digits);
  return (Math.round(a * f) - Math.round(b * f)) / f;
}

function swimTcDeltaFmt_(style) {
  if (style === 'g') return { bg: SWIM_TC.goodBg, color: SWIM_TC.good, bold: true };
  if (style === 'r') return { bg: SWIM_TC.badBg, color: SWIM_TC.bad, bold: true };
  if (style === 'n') return { bg: SWIM_TC.naBg, color: SWIM_TC.na, bold: true };
  return { color: '#B4C0CC' };
}

/**
 * Οι γραμμές (ορισμοί) του πίνακα ενός είδους: μόνο όσες έχουν τιμή σήμερα, στην προηγούμενη ή στο elite. head: η είσοδος της
 * σημερινής είναι του κεφαλιού (2.27.0).
 */
function swimTcRows_(L, kind, phases, sides, head) {
  var U = L.U;
  var angleNames = swimTechAngleNames_(phases.filter(function (p) { return p.kind === kind; }));
  var has = function (key) {
    return sides.some(function (s) { return s && s.values && s.values[key] !== undefined && s.values[key] !== null; });
  };
  var groups = [];
  SWIM_TECH_ROWS[kind].forEach(function (gr) {
    var rows = [];
    gr.keys.forEach(function (key) {
      if (key === '@angles') {
        angleNames.forEach(function (name) {
          var k = 'angle:' + name;
          if (!has(k)) return;
          rows.push({ key: k, label: (/^γωνία/i.test(name) ? swimL_(name) : swimT_('Γωνία: ') + swimL_(name)) + ' (°)', unit: 'a', best: '',
            digits: swimTcDigits_('a') });
        });
        return;
      }
      var m = swimTcMetric_(key, kind);
      if (!m || !has(key)) return;
      rows.push({ key: key, label: swimTechLabel_(m, U, head), unit: m.unit, best: m.best || '',
        digits: m.unit === 'n' ? swimTcCountDigits_(sides.map(function (s) { return s && s.values ? s.values[key] : null; })) : swimTcDigits_(m.unit, key) });
    });
    if (rows.length) groups.push({ id: gr.group, group: gr.group === 'Ταχύτητα ανά 5' ? swimTF_('Ταχύτητα ανά 5{0}', U) : swimT_(gr.group), rows: rows });
  });
  return groups;
}

/**
 * Ο πίνακας «Όλα τα νούμερα» ενός είδους: φάση, τιμή, σήμερα (ο μέσος όρος των προσπαθειών) και, με σύγκριση, η προηγούμενη και το
 * elite με το Δ τους. Οι τιμές σε L.layout.inputs.blocks (αλλάζουν χωρίς ανακατασκευή)· τα χρώματα των Δ στην υπογραφή (L.tcSig).
 */
function swimTcMainTable_(L, kind, row) {
  var g = L.g, race = L.race, cmp = L.cmp, W = 15;
  var phases = L.phases;
  var now = L.means[kind];
  if (!now || !now.n) return row;
  var prev = cmp.prev && cmp.prev.n && cmp.prev.n[kind] ? cmp.prev : null;
  var elite = cmp.elite && cmp.elite.values && Object.keys(cmp.elite.values[kind] || {}).length ? cmp.elite : null;
  var nowSide = { values: now.values };
  var groups = swimTcRows_(L, kind, phases, [nowSide, prev ? { values: prev.values[kind] } : null, elite ? { values: elite.values[kind] } : null],
    kind === 'start' && now.entryHead === true);
  if (!groups.length) return row;
  var C = swimTcColumns_(!!prev, !!elite);
  var title = kind === 'turn' ? swimT_('Όλα τα νούμερα της στροφής') : swimT_('Όλα τα νούμερα της εκκίνησης');
  var note = (kind === 'turn' ? swimT_('χρόνοι από την επαφή στον τοίχο (0)') : swimT_('χρόνοι από το σήμα (0)')) +
    (now.n > 1 ? ' · ' + swimTF_(kind === 'turn' ? 'μέσος όρος {0} στροφών' : 'μέσος όρος {0} εκκινήσεων', now.n) : '');
  var heads = {
    now: L.nowLabel, prev: prev ? prev.label || swimT_('Προηγούμενη') : '', dPrev: prev ? swimTF_('Δ {0}', prev.label || '') : '',
    elite: 'Elite', dElite: swimT_('Δ elite')
  };
  var headFmt = {
    now: { bg: SWIM_TC.nowBg, color: SWIM_TC.nowText }, prev: { bg: SWIM_TC.prevBg, color: SWIM_TC.prevText },
    elite: { bg: SWIM_TC.eliteBg, color: SWIM_TC.eliteText }
  };
  if (!prev && !elite) return swimTcCards_(L, kind, row, groups, title, note);
  row = swimKeep_(L, row, 'techMain');
  g.section(row, title, W);
  row++;
  g.set(row, 1, note, { italic: true, color: SWIM_COLORS.dim, size: 8, fmt: '@' });
  g.merge(row, 1, row, W);
  row++;
  // Κεφαλίδα
  g.set(row, C.group[0], swimT_('Φάση'), { bg: SWIM_COLORS.header, color: SWIM_COLORS.headerText, bold: true, size: 8, align: 'left', valign: 'middle' });
  g.set(row, C.group[1], '', { bg: SWIM_COLORS.header });
  g.merge(row, C.group[0], row, C.group[1]);
  g.set(row, C.label[0], swimT_('Μέτρηση'), { bg: SWIM_COLORS.header, color: SWIM_COLORS.headerText, bold: true, size: 8, align: 'left', valign: 'middle' });
  for (var c = C.label[0] + 1; c <= C.label[1]; c++) g.set(row, c, '', { bg: SWIM_COLORS.header });
  g.merge(row, C.label[0], row, C.label[1]);
  C.cols.forEach(function (key, i) {
    var f = headFmt[key] || { bg: SWIM_COLORS.header, color: SWIM_COLORS.headerText };
    g.set(row, C.c0 + i, heads[key], { bg: f.bg, color: f.color, bold: true, size: 8, align: 'center', valign: 'middle', wrap: true, fmt: '@' });
  });
  g.rowHeights[row] = 30;
  var head = row;
  row++;
  var first = row, values = [], sigs = [];
  groups.forEach(function (gr, gi) {
    var top = row;
    gr.rows.forEach(function (def, i) {
      var digits = def.digits;
      var fmtV = swimTcFmtDigits_(digits), fmtD = swimTcFmtDigits_(digits, true);
      var nv = now.values[def.key];
      var pv = prev ? prev.values[kind][def.key] : undefined;
      var ev = elite ? elite.values[kind][def.key] : undefined;
      pv = pv === undefined ? null : pv;
      ev = ev === undefined ? null : ev;
      var dp = prev ? swimTcDelta_(nv, pv, digits) : null, de = elite ? swimTcDelta_(nv, ev, digits) : null;
      var stP = swimTcDeltaStyle_(def.best, dp), stE = swimTcDeltaStyle_(def.best, de);
      if (prev) sigs.push(stP);
      if (elite) sigs.push(stE);
      var bg = gi % 2 ? '#FAFBFD' : '#FFFFFF';
      g.set(row, C.label[0], def.label, { size: 9, color: SWIM_COLORS.text, fmt: '@', bg: bg, wrap: true });
      for (var cc = C.label[0] + 1; cc <= C.label[1]; cc++) g.set(row, cc, '', { bg: bg });
      g.merge(row, C.label[0], row, C.label[1]);
      var vals = [];
      C.cols.forEach(function (key, k) {
        var col = C.c0 + k;
        if (key === 'now') { g.set(row, col, '', { fmt: fmtV, bold: true, align: 'center', size: 10, bg: '#FFFBF0', color: SWIM_COLORS.text }); vals.push(swimV_(nv, digits)); }
        if (key === 'prev') { g.set(row, col, '', { fmt: fmtV, align: 'center', size: 9, bg: bg, color: SWIM_TC.prevText }); vals.push(pv === null ? '—' : swimV_(pv, digits)); }
        if (key === 'elite') { g.set(row, col, '', { fmt: fmtV, align: 'center', size: 9, bg: bg, color: SWIM_TC.eliteText }); vals.push(ev === null ? '—' : swimV_(ev, digits)); }
        if (key === 'dPrev' || key === 'dElite') {
          var d = key === 'dPrev' ? dp : de, st = key === 'dPrev' ? stP : stE, f = swimTcDeltaFmt_(st);
          g.set(row, col, '', { fmt: fmtD, align: 'center', size: 9, bg: f.bg || bg, color: f.color, bold: !!f.bold });
          vals.push(d === null ? '—' : d);
        }
      });
      values.push(vals);
      row++;
    });
    // Η φάση: ένα κελί σε όλες τις γραμμές της ομάδας.
    g.set(top, C.group[0], gr.group, { bold: true, size: 9, color: SWIM_COLORS.title, bg: SWIM_COLORS.label, valign: 'top', wrap: true, fmt: '@' });
    for (var rr = top; rr < row; rr++) for (var c2 = C.group[0]; c2 <= C.group[1]; c2++) if (rr !== top || c2 !== C.group[0]) g.set(rr, c2, '', { bg: SWIM_COLORS.label });
    g.merge(top, C.group[0], row - 1, C.group[1]);
  });
  L.layout.inputs.blocks.push({ r: first, c: C.c0, values: values });
  g.box(head, 1, row - 1, W);
  L.tcSig.push(kind + ':' + sigs.join('') + ':' + groups.map(function (gr) { return gr.rows.map(function (d) { return d.digits; }).join(''); }).join(''));
  swimKeepEnd_(L, 'techMain', row - 1, Math.min(row - 1, first + 3));
  return row + 1;
}

/**
 * «Όλα τα νούμερα» χωρίς σύγκριση (όπως το δείγμα 2): οι τιμές κάθε φάσης σε κάρτες, σε δύο στήλες (αριστερά A-G, δεξιά H-O, με
 * περίπου τις ίδιες γραμμές), και οι χρόνοι από τον τοίχο (ή από το σήμα) σε έναν πίνακα +5 / +10 / +15. Οι ταχύτητες ανά 5 μ. στο
 * γράφημα της ταχύτητας από κάτω. Οι τιμές σε δύο μπλοκ (ένα ανά στήλη) και ένα ανά γραμμή του πίνακα των χρόνων.
 */
function swimTcCards_(L, kind, row, groups, title, note) {
  var g = L.g, W = 15, now = L.means[kind], U = L.U;
  var timesId = kind === 'turn' ? 'Χρόνοι από τον τοίχο' : 'Χρόνοι από το σήμα';
  var speedShown = swimTcSpeedRows_(L, kind, false).filter(function (d) { return now.values[d.key] !== undefined; }).length >= 2;
  var cards = groups.filter(function (gr) { return gr.id !== timesId && !(gr.id === 'Ταχύτητα ανά 5' && speedShown); });
  var matrix = (kind === 'turn'
    ? [{ label: swimT_('Από τον τοίχο'), keys: ['out5', 'out10', 'out15'] }, { label: swimTF_('Από τα -5{0}', U), keys: ['inOut5', 'inOut10', 'inOut15'] }]
    : [{ label: swimT_('Από το σήμα'), keys: ['t5', 't10', 't15'] }]).filter(function (m) {
    return m.keys.some(function (k) { return now.values[k] !== undefined; });
  });
  if (!cards.length && !matrix.length) return row;
  // Οι κάρτες με τη σειρά τους: οι πρώτες αριστερά, οι υπόλοιπες δεξιά, εκεί που οι δύο στήλες βγαίνουν πιο ίσες.
  var size = function (gr) { return 1 + gr.rows.length; };
  var total = cards.reduce(function (a, gr) { return a + size(gr); }, 0);
  var split = cards.length, best = Infinity, acc = 0;
  for (var k = 1; k < cards.length; k++) {
    acc += size(cards[k - 1]);
    var most = Math.max(acc, total - acc);
    if (most < best) { best = most; split = k; }
  }
  row = swimKeep_(L, row, 'techMain');
  g.section(row, title, W);
  row++;
  g.set(row, 1, note, { italic: true, color: SWIM_COLORS.dim, size: 8, fmt: '@' });
  g.merge(row, 1, row, W);
  row++;
  var top = row, bottom = row;
  [cards.slice(0, split), cards.slice(split)].forEach(function (list, ci) {
    if (!list.length) return;
    var c1 = ci === 0 ? 1 : 8, cv = ci === 0 ? 7 : 15;
    var r = top, vals = [];
    list.forEach(function (gr) {
      var cardTop = r;
      g.set(r, c1, gr.group, { bold: true, size: 9, color: SWIM_COLORS.title, bg: SWIM_COLORS.label, fmt: '@' });
      for (var c = c1 + 1; c <= cv; c++) g.set(r, c, '', { bg: SWIM_COLORS.label });
      g.merge(r, c1, r, cv);
      vals.push(['']);
      r++;
      gr.rows.forEach(function (def) {
        g.set(r, c1, def.label, { size: 9, color: SWIM_COLORS.text, fmt: '@', wrap: true });
        for (var c2 = c1 + 1; c2 < cv; c2++) g.set(r, c2, '', {});
        g.merge(r, c1, r, cv - 1);
        g.set(r, cv, '', { fmt: swimTcFmtDigits_(def.digits), bold: true, align: 'center', size: 10, color: SWIM_COLORS.text, bg: '#FFFBF0' });
        vals.push([swimV_(now.values[def.key], def.digits)]);
        r++;
      });
      g.box(cardTop, c1, r - 1, cv);
    });
    L.layout.inputs.blocks.push({ r: top, c: cv, values: vals });
    bottom = Math.max(bottom, r);
  });
  var r2 = bottom;
  if (matrix.length) {
    if (cards.length) { g.rowHeights[r2] = 8; r2++; }
    var hdr = r2;
    var hf = { bg: SWIM_COLORS.header, color: SWIM_COLORS.headerText, bold: true, size: 8, fmt: '@', valign: 'middle' };
    g.set(hdr, 1, swimT_('Χρόνοι (s)'), hf);
    for (var c3 = 2; c3 <= 6; c3++) g.set(hdr, c3, '', { bg: SWIM_COLORS.header });
    g.merge(hdr, 1, hdr, 6);
    (kind === 'turn' ? ['+5', '+10', '+15'] : ['5', '10', '15']).forEach(function (h, i) {
      var c = 7 + 3 * i;
      g.set(hdr, c, h + U, { bg: SWIM_COLORS.header, color: SWIM_COLORS.headerText, bold: true, size: 8, fmt: '@', align: 'center', valign: 'middle' });
      g.set(hdr, c + 1, '', { bg: SWIM_COLORS.header }); g.set(hdr, c + 2, '', { bg: SWIM_COLORS.header });
      g.merge(hdr, c, hdr, c + 2);
    });
    g.rowHeights[hdr] = 24;
    r2++;
    matrix.forEach(function (m) {
      g.set(r2, 1, m.label, { size: 9, color: SWIM_COLORS.text, fmt: '@' });
      for (var c4 = 2; c4 <= 6; c4++) g.set(r2, c4, '', {});
      g.merge(r2, 1, r2, 6);
      var line = [];
      m.keys.forEach(function (key, i) {
        var c = 7 + 3 * i;
        g.set(r2, c, '', { fmt: '0.00', bold: true, align: 'center', size: 10, color: SWIM_COLORS.text, bg: '#FFFBF0' });
        g.set(r2, c + 1, '', { bg: '#FFFBF0' }); g.set(r2, c + 2, '', { bg: '#FFFBF0' });
        g.merge(r2, c, r2, c + 2);
        line.push(swimV_(now.values[key], 2), '', '');
      });
      L.layout.inputs.blocks.push({ r: r2, c: 7, values: [line] });
      r2++;
    });
    g.box(hdr, 1, r2 - 1, W);
  }
  L.tcSig.push(kind + ':cards' + split + ':' + groups.map(function (gr) { return gr.rows.map(function (d) { return d.digits; }).join(''); }).join(''));
  swimKeepEnd_(L, 'techMain', r2 - 1, Math.min(r2 - 1, top + 3));
  return r2 + 1;
}

/** Γραμμές του γραφήματος ταχύτητας ενός είδους: με elite τα τμήματα που έχει και το elite, αλλιώς ανά 5 μ. */
function swimTcSpeedRows_(L, kind, withElite) {
  var U = L.U;
  if (withElite) {
    return kind === 'turn'
      ? [{ key: 'vApproach', label: swimTF_('-5{0} → τοίχος', U) }, { key: 'segOut', label: swimT_('τοίχος → έξοδος') },
        { key: 'seg15', label: swimTF_('έξοδος → +15{0}', U) }, { key: 'segAll', label: swimTF_('τοίχος → +15{0}', U) }]
      : [{ key: 'segOut', label: swimT_('αποδέσμευση → έξοδος') }, { key: 'seg15', label: swimTF_('έξοδος → 15{0}', U) },
        { key: 'segAll', label: swimTF_('αποδέσμευση → 15{0}', U) }];
  }
  var rows = kind === 'turn' ? [{ key: 'vApproach', label: swimTF_('-5{0} → τοίχος', U) }] : [];
  return rows.concat(kind === 'turn'
    ? [{ key: 'v0_5', label: swimTF_('τοίχος → +5{0}', U) }, { key: 'v5_10', label: swimTF_('+5 → +10{0}', U) }, { key: 'v10_15', label: swimTF_('+10 → +15{0}', U) }]
    : [{ key: 'v0_5', label: swimTF_('0 → 5{0}', U) }, { key: 'v5_10', label: swimTF_('5 → 10{0}', U) }, { key: 'v10_15', label: swimTF_('10 → 15{0}', U) }]);
}

/**
 * Η ταχύτητα ανά τμήμα: το γράφημα αριστερά, δεξιά ο πίνακάς του (από αυτόν διαβάζει το γράφημα) και, με elite αγωνίσματος, η θέση
 * στα «Επίπεδα» (τοίχος → +15 στις στροφές, 0–15 στις εκκινήσεις).
 */
function swimTcSpeedBlock_(L, kind, row) {
  var g = L.g, cmp = L.cmp, W = 15;
  var now = L.means[kind];
  if (!now || !now.n) return row;
  var prev = cmp.prev && cmp.prev.n && cmp.prev.n[kind] ? cmp.prev : null;
  var elite = cmp.elite && cmp.elite.values && Object.keys(cmp.elite.values[kind] || {}).length ? cmp.elite : null;
  var defs = swimTcSpeedRows_(L, kind, !!elite).filter(function (d) {
    return now.values[d.key] !== undefined || (prev && prev.values[kind][d.key] !== undefined) || (elite && elite.values[kind][d.key] !== undefined);
  });
  if (defs.length < 2 || defs.filter(function (d) { return now.values[d.key] !== undefined; }).length < 1) return row;
  var series = [];
  if (prev) series.push({ key: 'prev', name: prev.label || swimT_('Προηγούμενη'), color: SWIM_TC.prev, bg: SWIM_TC.prevBg, text: SWIM_TC.prevText, vals: prev.values[kind] });
  series.push({ key: 'now', name: L.nowLabel, color: SWIM_TC.now, bg: SWIM_TC.nowBg, text: SWIM_TC.nowText, vals: now.values });
  if (elite) series.push({ key: 'elite', name: 'Elite', color: SWIM_TC.elite, bg: SWIM_TC.eliteBg, text: SWIM_TC.eliteText, vals: elite.values[kind] });
  var levels = elite && cmp.levels ? cmp.levels[kind] : null;
  var tRows = 2 + defs.length, lRows = levels ? 3 + SWIM_BENCH_LEVELS.length + 2 : 0;
  var rightRows = tRows + lRows;
  row = swimKeep_(L, row, 'techSpeed', true);
  g.set(row, 1, kind === 'turn' ? swimT_('Ταχύτητα ανά τμήμα της στροφής (m/s)') : swimT_('Ταχύτητα ανά τμήμα της εκκίνησης (m/s)'),
    { bold: true, color: SWIM_COLORS.title, size: 10, fmt: '@' });
  g.merge(row, 1, row, W);
  row++;
  var top = row;
  // Ο πίνακας του γραφήματος (στήλες H-O): τμήμα, και μία στήλη για κάθε σειρά.
  var lc = 8, vc = 15 - series.length + 1;
  g.set(top, lc, swimT_('Τμήμα'), { bg: SWIM_COLORS.header, color: SWIM_COLORS.headerText, bold: true, size: 8, fmt: '@' });
  for (var c = lc + 1; c < vc; c++) g.set(top, c, '', { bg: SWIM_COLORS.header });
  g.merge(top, lc, top, vc - 1);
  series.forEach(function (s, i) { g.set(top, vc + i, s.name, { bg: s.bg, color: s.text, bold: true, size: 8, align: 'center', fmt: '@', wrap: true }); });
  var vals = [];
  defs.forEach(function (d, i) {
    var r = top + 1 + i;
    g.set(r, lc, d.label, { size: 9, color: SWIM_COLORS.text, fmt: '@' });
    for (var cc = lc + 1; cc < vc; cc++) g.set(r, cc, '', {});
    g.merge(r, lc, r, vc - 1);
    var line = [];
    series.forEach(function (s, k) {
      g.set(r, vc + k, '', { fmt: '0.00', align: 'center', size: 9, bold: s.key === 'now', color: s.key === 'now' ? SWIM_COLORS.text : s.text });
      var v = s.vals[d.key];
      line.push(v === undefined || v === null ? '' : swimV_(v, 2));
    });
    vals.push(line);
  });
  L.layout.inputs.blocks.push({ r: top + 1, c: vc, values: vals });
  g.box(top, lc, top + defs.length, 15);
  // Το γράφημα (αριστερά): κατηγορίες τα τμήματα, σειρές οι στήλες του πίνακα.
  var col = function (c) { return swimColLetter_(c); };
  var ranges = [col(lc) + (top + 1) + ':' + col(lc) + (top + defs.length)];
  series.forEach(function (s, k) { ranges.push(col(vc + k) + (top + 1) + ':' + col(vc + k) + (top + defs.length)); });
  var spec = { type: 'column', title: kind === 'turn' ? swimT_('Στροφή: ταχύτητα ανά τμήμα (m/s)') : swimT_('Εκκίνηση: ταχύτητα ανά τμήμα (m/s)'),
    ranges: ranges, colors: series.map(function (s) { return s.color; }), vTitle: 'm/s', labels: series.map(function (s) { return s.name; }),
    seriesNames: series.map(function (s) { return s.name; }) };
  var base = spec.type + '|' + spec.title + '|' + kind;
  spec.key = 'chart-' + swimHash_(base);
  spec.row = top;
  spec.col = 1;
  spec.offsetX = 0;
  spec.width = SWIM_PAIR.width;
  spec.height = SWIM_CHART_H;
  L.layout.charts.push(spec);
  // Τα «Επίπεδα» κάτω από τον πίνακα.
  if (levels) {
    var lt = top + tRows + 1;
    g.set(lt, lc, swimTF_('Θέση στα Επίπεδα · {0}', kind === 'turn' ? swimTF_('τοίχος → +15{0}', L.U) : swimTF_('0 → 15{0} (σήμα)', L.U)),
      { bold: true, size: 9, color: SWIM_COLORS.title, fmt: '@' });
    for (var c3 = lc + 1; c3 <= 15; c3++) g.set(lt, c3, '', {});
    g.merge(lt, lc, lt, 15);
    g.set(lt + 1, lc, cmp.levels.label || '', { italic: true, size: 8, color: SWIM_COLORS.dim, fmt: '@' });
    for (c3 = lc + 1; c3 <= 15; c3++) g.set(lt + 1, c3, '', {});
    g.merge(lt + 1, lc, lt + 1, 15);
    var lv = [];
    SWIM_BENCH_LEVELS.forEach(function (name, i) {
      var r = lt + 2 + i;
      g.set(r, lc, swimL_(name), { size: 9, color: SWIM_COLORS.text, fmt: '@', bg: SWIM_TC.eliteBg });
      for (var c4 = lc + 1; c4 < 15; c4++) g.set(r, c4, '', { bg: SWIM_TC.eliteBg });
      g.merge(r, lc, r, 14);
      g.set(r, 15, levels.values[i] === null || levels.values[i] === undefined ? '—' : swimV_(levels.values[i], 2),
        { fmt: '0.00', align: 'center', size: 9, bold: true, color: SWIM_TC.eliteText, bg: SWIM_TC.eliteBg });
      lv.push(levels.values[i]);
    });
    var ar = lt + 2 + SWIM_BENCH_LEVELS.length;
    var key = kind === 'turn' ? 'out15' : 't15';
    var mine = now.values[key];
    g.set(ar, lc, swimTF_('{0} (σήμερα)', L.athleteWord), { bold: true, size: 9, color: SWIM_TC.nowText, fmt: '@', bg: SWIM_TC.nowBg });
    for (var c5 = lc + 1; c5 < 15; c5++) g.set(ar, c5, '', { bg: SWIM_TC.nowBg });
    g.merge(ar, lc, ar, 14);
    g.set(ar, 15, '', { fmt: '0.00', align: 'center', size: 10, bold: true, color: SWIM_COLORS.text, bg: SWIM_TC.nowBg });
    L.layout.inputs.blocks.push({ r: ar, c: 15, values: [[mine === undefined ? '' : swimV_(mine, 2)]] });
    // Πόσο απέχει από το πιο αργό επίπεδο που υπάρχει (π.χ. Junior μετάλλιο).
    var lastI = -1;
    for (var q = lv.length - 1; q >= 0; q--) if (lv[q] !== null && lv[q] !== undefined) { lastI = q; break; }
    if (lastI >= 0 && mine !== undefined) {
      var gap = swimTcDelta_(mine, lv[lastI], 2), st = gap > 0 ? 'r' : 'g', f = swimTcDeltaFmt_(st);
      g.set(ar + 1, lc, swimTF_('Δ ως το «{0}»', swimL_(SWIM_BENCH_LEVELS[lastI])), { size: 8, color: SWIM_COLORS.dim, fmt: '@' });
      for (var c6 = lc + 1; c6 < 15; c6++) g.set(ar + 1, c6, '', {});
      g.merge(ar + 1, lc, ar + 1, 14);
      g.set(ar + 1, 15, '', { fmt: '+0.00;-0.00;0.00', align: 'center', size: 9, bold: true, color: f.color, bg: f.bg });
      L.layout.inputs.blocks.push({ r: ar + 1, c: 15, values: [[gap]] });
      L.tcSig.push('lv' + kind + st);
    }
    g.box(lt + 2, lc, ar, 15);
  }
  var used = Math.max(SWIM_CHART_ROWS, rightRows);
  swimKeepEnd_(L, 'techSpeed', top + used - 1);
  return top + used + 1;
}

/**
 * (2.18.0) Ο πίνακας μιας εκκίνησης ή στροφής από το Kinovea (εικόνα: οι τιμές της, η ταχύτητα ως συνεχής γραμμή από τα σημεία
 * μέτρησης και η μέση ταχύτητα κάθε τμήματος), μεγάλος, ολόκληρος σε μία σελίδα. Με πολλές προσπάθειες ο πίνακας της καλύτερης (το
 * Kinovea τη διαλέγει· ο τίτλος της είναι πάνω στην εικόνα). Επιστρέφει την επόμενη γραμμή (την ίδια χωρίς πίνακα).
 */
function swimTcPanel_(L, kind, row) {
  var gr = L.race.graphics, id = gr ? gr['panel-' + kind] : '';
  var now = L.means[kind];
  if (!id || !now || !now.n) return row;
  var g = L.g, W = 15;
  row = swimKeep_(L, row, 'techPanel', true);
  var title = kind === 'turn' ? swimT_('Ο πίνακας της στροφής (Kinovea)') : swimT_('Ο πίνακας της εκκίνησης (Kinovea)');
  if (now.n > 1) title += ' · ' + swimTF_(kind === 'turn' ? 'η καλύτερη από {0} στροφές' : 'η καλύτερη από {0} εκκινήσεις', now.n);
  g.section(row, title, W);
  var full = swimLayoutWidth_(W);
  var top = row + 1, rows = Math.ceil((SWIM_GRAPHIC.height + 8) / SWIM_ROW_H);
  L.layout.images.push({ fileId: id, row: top, x: Math.round((full - SWIM_GRAPHIC.width) / 2), offsetY: 4,
    width: SWIM_GRAPHIC.width, height: SWIM_GRAPHIC.height, fit: true });
  swimKeepEnd_(L, 'techPanel', top + rows - 1);
  return top + rows + 1;
}

/** (2.18.0) Η ανάλυση συγκρίνεται για αυτό το είδος (με την προηγούμενη ή με elite): το γράφημα της ταχύτητας δείχνει και αυτές. */
function swimTcHasCompare_(L, kind) {
  var cmp = L.cmp;
  var prev = cmp.prev && cmp.prev.n && cmp.prev.n[kind];
  var elite = cmp.elite && cmp.elite.values && Object.keys(cmp.elite.values[kind] || {}).length;
  return !!(prev || elite);
}

/** Οι πλακίδια της πρώτης σελίδας με τη σύγκριση από κάτω (μία γραμμή για την προηγούμενη και μία για το elite). */
function swimTcTiles_(L, row) {
  var g = L.g, cmp = L.cmp;
  var tiles = [];
  var add = function (kind, key, cap, sub, digits, best) {
    var m = L.means[kind];
    if (!m || m.values[key] === undefined) return;
    if (digits === null) {
      // Ένα πλήθος: ακέραιο, ή με ένα δεκαδικό όταν ο μέσος όρος (ή η σύγκριση) δεν είναι ακέραιος.
      var others = [cmp.prev, cmp.elite].map(function (s) { return s && s.values && s.values[kind] ? s.values[kind][key] : null; });
      digits = swimTcCountDigits_([m.values[key]].concat(others));
      L.tcSig.push('tile-' + key + digits);
    }
    // Με πολλές προσπάθειες: ο μέσος όρος, και η καλύτερη όπου υπάρχει «καλύτερη» (όχι στους δελφινισμούς ή στην απόσταση της εξόδου).
    var many = m.n > 1 ? (m.best[key] !== undefined ? swimTF_('μ.ό. {0} · καλύτερη {1}', m.n, swimTcStr_(m.best[key], digits)) : swimTF_('μ.ό. {0} προσπαθειών', m.n)) : sub;
    tiles.push({ kind: kind, key: key, cap: cap, sub: many, v: m.values[key], digits: digits, best: best });
  };
  var both = L.means.turn.n && L.means.start.n;
  if (L.means.turn.n) {
    add('turn', 'turnTime', swimT_('ΧΡΟΝΟΣ ΣΤΡΟΦΗΣ'), swimT_('τελ. χεριά → αποκόλληση'), 2, 'min');
    add('turn', 'inOut15', swimTF_('-5 → +15{0}', L.U).toUpperCase(), swimT_('όλη η στροφή'), 2, 'min');
    add('turn', 'out15', swimTF_('ΤΟΙΧΟΣ → +15{0}', L.U.toUpperCase()), swimT_('από την επαφή'), 2, 'min');
  }
  if (L.means.start.n) {
    add('start', 'blockTime', swimT_('ΑΠΟΔΕΣΜΕΥΣΗ'), swimT_('από το σήμα'), 2, 'min');
    add('start', 't15', swimTF_('ΣΤΑ 15{0}', L.U.toUpperCase()), swimT_('από το σήμα'), 2, 'min');
    add('start', 'entryDist', L.means.start.entryHead ? swimT_('ΕΙΣΟΔΟΣ ΚΕΦΑΛΙΟΥ') : swimT_('ΕΙΣΟΔΟΣ'), swimTF_('{0} από τον τοίχο', L.U), 1, 'max');
  }
  if (!both) {
    var k = L.means.turn.n ? 'turn' : 'start';
    add(k, 'kicks', swimT_('ΔΕΛΦΙΝΙΣΜΟΙ'), swimT_('υποβρύχιοι'), null, '');
    add(k, 'breakoutDist', swimT_('ΕΞΟΔΟΣ'), swimTF_('{0} από τον τοίχο', L.U), 1, '');
  }
  var evalTile = null;
  if (L.evalList.length) {
    var good = 0, scored = 0;
    L.evalList.forEach(function (e) { if (e.scored) { good += e.good; scored += e.scoredCount; } });
    if (scored) evalTile = { cap: swimT_('ΑΞΙΟΛΟΓΗΣΗ'), text: good + '/' + scored, sub: swimTF_('σωστά · {0}%', Math.round(100 * good / scored)), good: good, scored: scored };
  }
  tiles = tiles.slice(0, evalTile ? 6 : 7);
  if (!tiles.length && !evalTile) return row;
  var withCmp = !!(cmp.prev || cmp.elite);
  var prevEval = withCmp && cmp.prev && evalTile ? swimTcEvalScore_(cmp.prev.evals, L.evalList) : null;
  var rCap = row, rVal = row + 1, rSub = row + 2, rP = row + 3, rE = row + (cmp.prev ? 4 : 3);
  var blocks = {};
  var put = function (r, c, v) { (blocks[r] = blocks[r] || []).push({ c: c, v: v }); };
  var all = tiles.map(function (t) { return t; });
  if (evalTile) all.push(evalTile);
  all.forEach(function (t, i) {
    var c = 1 + 2 * i, isEval = t === evalTile;
    var bg = isEval ? '#E6F7FE' : SWIM_COLORS.kpi;
    g.set(rCap, c, t.cap, { bold: true, size: 8, color: SWIM_COLORS.dim, bg: bg, align: 'center', wrap: true, fmt: '@' }); g.set(rCap, c + 1, '', { bg: bg }); g.merge(rCap, c, rCap, c + 1);
    g.set(rVal, c, '', { bold: true, size: 20, color: isEval ? '#006E99' : SWIM_COLORS.title, bg: bg, align: 'center', fmt: isEval ? '@' : swimTcFmtDigits_(t.digits) });
    g.set(rVal, c + 1, '', { bg: bg }); g.merge(rVal, c, rVal, c + 1);
    put(rVal, c, isEval ? t.text : swimV_(t.v, t.digits));
    g.set(rSub, c, '', { size: 8, color: SWIM_COLORS.dim, bg: bg, align: 'center', wrap: true, fmt: '@' }); g.set(rSub, c + 1, '', { bg: bg }); g.merge(rSub, c, rSub, c + 1);
    put(rSub, c, t.sub);
    if (!withCmp) return;
    var line = function (r, side, label) {
      var txt = '', d = null, st = 'x', fmtD = '@';
      if (isEval) {
        if (side === 'prev' && prevEval) { txt = label + ' ' + prevEval.good + '/' + prevEval.scored; d = t.good - prevEval.good; st = d > 0 ? 'g' : (d < 0 ? 'r' : 'n'); fmtD = '+0;-0;0'; }
        else txt = label + ' —';
      } else {
        var s = side === 'prev' ? cmp.prev : cmp.elite;
        var v = s && s.values && s.values[t.kind] ? s.values[t.kind][t.key] : undefined;
        if (v === undefined || v === null) txt = label + ' —';
        else {
          txt = label + ' ' + swimTcStr_(v, t.digits);
          d = swimTcDelta_(t.v, v, t.digits);
          st = swimTcDeltaStyle_(t.best, d);
          fmtD = swimTcFmtDigits_(t.digits, true);
        }
      }
      var f = swimTcDeltaFmt_(st);
      g.set(r, c, '', { size: 7, color: SWIM_COLORS.dim, bg: bg, align: 'center', fmt: '@' });
      g.set(r, c + 1, '', { size: 8, align: 'center', fmt: fmtD, bold: !!f.bold, color: f.color || SWIM_COLORS.dim, bg: f.bg || bg });
      put(r, c, txt);
      put(r, c + 1, d === null ? '' : d);
      L.tcSig.push('t' + i + side + st);
    };
    if (cmp.prev) line(rP, 'prev', cmp.prev.label || swimT_('Προηγούμενη'));
    if (cmp.elite) line(rE, 'elite', 'elite');
  });
  Object.keys(blocks).forEach(function (r) {
    var list = blocks[r].sort(function (a, b) { return a.c - b.c; });
    var c0 = list[0].c, c1 = list[list.length - 1].c, vals = [];
    for (var c = c0; c <= c1; c++) vals.push('');
    list.forEach(function (x) { vals[x.c - c0] = x.v; });
    L.layout.inputs.blocks.push({ r: Number(r), c: c0, values: [vals] });
  });
  g.rowHeights[rCap] = 18; g.rowHeights[rVal] = 34; g.rowHeights[rSub] = 22;
  var lastRow = rSub;
  if (withCmp) {
    if (cmp.prev) { g.rowHeights[rP] = 17; lastRow = rP; }
    if (cmp.elite) { g.rowHeights[rE] = 17; lastRow = rE; }
  }
  g.rowHeights[lastRow + 1] = 10;
  return lastRow + 2;
}

/** Το σύνολο της αξιολόγησης της προηγούμενης με τα ίδια φύλλα κριτηρίων (για το πλακίδιο). */
function swimTcEvalScore_(prevEvals, nowEvals) {
  var sheets = {};
  nowEvals.forEach(function (e) { sheets[e.sheet] = true; });
  var good = 0, scored = 0, any = false;
  (prevEvals || []).forEach(function (e) {
    if (!sheets[e.sheet] || !e.scored) return;
    good += e.good; scored += e.scoredCount; any = true;
  });
  return any && scored ? { good: good, scored: scored } : null;
}

/** Η γραμμή κάτω από τον τίτλο που λέει με τι συγκρίνεται το report. */
function swimTcCompareLine_(L, row) {
  var g = L.g, cmp = L.cmp;
  if (!cmp.prev && !cmp.elite) return row;
  var parts = [];
  if (cmp.prev) parts.push(swimTF_('με {0} ({1})', L.sameWord, cmp.prev.date || cmp.prev.label));
  if (cmp.elite) parts.push(swimTF_('με elite: {0}', cmp.elite.label));
  g.set(row, 1, '⇄  ' + swimT_('Σύγκριση ') + parts.join(swimT_(' και ')), { bold: true, size: 10, color: SWIM_COLORS.title, bg: SWIM_COLORS.kpi, fmt: '@', wrap: true });
  for (var c = 2; c <= 15; c++) g.set(row, c, '', { bg: SWIM_COLORS.kpi });
  g.merge(row, 1, row, 15);
  g.rowHeights[row] = 22;
  g.set(row + 1, 1, swimT_('Δ = σήμερα − σύγκριση · πράσινο: καλύτερα · κόκκινο: χειρότερα · γκρι: χωρίς «καλύτερο» (π.χ. πόσοι δελφινισμοί) · —: δεν υπάρχει τιμή'),
    { size: 8, color: SWIM_COLORS.dim, bg: SWIM_COLORS.kpi, fmt: '@', wrap: true });
  for (c = 2; c <= 15; c++) g.set(row + 1, c, '', { bg: SWIM_COLORS.kpi });
  g.merge(row + 1, 1, row + 1, 15);
  g.rowHeights[row + 1] = 18;
  g.rowHeights[row + 2] = 8;
  return row + 3;
}

/** Οι στήλες και οι θέσεις (px) των εικόνων ανά πλήθος σε μια σειρά: 1 (σε όλο το πλάτος, στο σχήμα της), 2 (όπως τα ζεύγη) ή 3. */
function swimTcBoxes_(n, aspect) {
  if (n === 1) {
    // Όχι πιο ψηλή από μια φαρδιά εικόνα (2,2:1) σε όλο το πλάτος: μια εικόνα 16:9 ή κάθετη στη στοίβα μπαίνει ολόκληρη στο πλαίσιο.
    var w1 = 1100, h1 = Math.min(SWIM_TC_STACK_H, Math.round(w1 / (aspect > 0 ? aspect : 16 / 9)));
    return [{ x: 12, w: w1, h: h1, c: [1, 15] }];
  }
  if (n >= 3) {
    var w = 360, h = Math.round(w * 9 / 16);
    return [{ x: 0, w: w, h: h, c: [1, 4] }, { x: 382, w: w, h: h, c: [6, 9] }, { x: 764, w: w, h: h, c: [11, 15] }];
  }
  var right = swimColumnAt_(SWIM_PAIR.right).col;
  return [{ x: 0, w: SWIM_PAIR.width, h: SWIM_PAIR.imageHeight, c: [1, right - 1] },
    { x: SWIM_PAIR.right, w: SWIM_PAIR.width, h: SWIM_PAIR.imageHeight, c: [right, 15] }];
}

/** Πολύ φαρδιά εικόνα (π.χ. οι οθόνες μιας ομάδας στη σειρά): μόνη της σε όλο το πλάτος, για να φαίνεται. */
var SWIM_TC_WIDE = 2.2;
/** Το μεγαλύτερο ύψος (px) μιας εικόνας μόνης της σε όλο το πλάτος (1100 / 2,2). */
var SWIM_TC_STACK_H = 500;

function swimTcAspect_(o) {
  return o && o.w > 0 && o.h > 0 ? o.w / o.h : 16 / 9;
}

/** Το ίδιο γεγονός σε άλλη ανάλυση (το πρώτο του ίδιου είδους): με το γεγονός, αλλιώς με το στάδιο. */
function swimTcMatchSnap_(list, s, kind) {
  var key = String(s.event || '').trim(), stage = String(s.stage || '').trim();
  var same = function (x) { return !kind || !x.kind || x.kind === kind; };
  var hit = null;
  if (key) hit = list.filter(function (x) { return same(x) && x.event === key; })[0];
  if (!hit && stage) hit = list.filter(function (x) { return same(x) && (x.stage === stage || x.event === stage); })[0];
  return hit || null;
}

/**
 * Μια σειρά εικόνων (cells: { fileId, lines: [τίτλος, κείμενο], color }) στα πλαίσια boxes, με δύο γραμμές κειμένου κάτω από
 * την καθεμία. Επιστρέφει την επόμενη γραμμή. Τα κείμενα στο layout.inputs.blocks (αλλάζουν χωρίς ανακατασκευή).
 */
function swimTcImageRow_(L, r, cells, boxes, empty) {
  var g = L.g;
  var put = function (rr, c, v) { L.layout.inputs.blocks.push({ r: rr, c: c, values: [[v]] }); };
  var h = Math.max.apply(null, boxes.slice(0, cells.length).map(function (b) { return b.h; }));
  var n = Math.ceil((h + 8) / SWIM_ROW_H);
  var capH = 22, comH = 18;
  cells.forEach(function (cell, k) {
    var box = boxes[k];
    if (cell.fileId) L.layout.images.push({ fileId: cell.fileId, row: r, x: box.x, offsetY: 4, width: box.w, height: box.h, fit: true });
    else {
      g.set(r, box.c[0], empty || swimT_('(χωρίς εικόνα)'), { italic: true, color: SWIM_COLORS.dim, fmt: '@' });
      for (var ce = box.c[0] + 1; ce <= box.c[1]; ce++) g.set(r, ce, '', {});
      g.merge(r, box.c[0], r, box.c[1]);
    }
    g.set(r + n, box.c[0], '', { bold: true, size: 9, color: cell.color || SWIM_COLORS.title, fmt: '@', wrap: true });
    for (var c = box.c[0] + 1; c <= box.c[1]; c++) g.set(r + n, c, '', {});
    g.merge(r + n, box.c[0], r + n, box.c[1]);
    put(r + n, box.c[0], cell.lines[0] || '');
    g.set(r + n + 1, box.c[0], '', { size: 8, color: SWIM_COLORS.text, fmt: '@', wrap: true, valign: 'top' });
    for (c = box.c[0] + 1; c <= box.c[1]; c++) g.set(r + n + 1, c, '', {});
    g.merge(r + n + 1, box.c[0], r + n + 1, box.c[1]);
    put(r + n + 1, box.c[0], cell.lines[1] || '');
    var width = 0;
    for (c = box.c[0]; c <= box.c[1]; c++) width += swimColumnWidth_(c);
    if (cell.lines[0]) capH = Math.max(capH, swimTextHeight_(cell.lines[0], width, 9, true));
    if (cell.lines[1]) comH = Math.max(comH, swimTextHeight_(cell.lines[1], width, 8, false));
  });
  g.exactHeights[r + n] = capH;
  g.exactHeights[r + n + 1] = Math.min(comH, 160);
  return r + n + 2;
}

/**
 * Οι φάσεις: τα στιγμιότυπα της ανάλυσης. Χωρίς σύγκριση δύο ανά σειρά· με σύγκριση κάθε στιγμιότυπο σε μία σειρά, δίπλα το ίδιο
 * γεγονός της προηγούμενης ανάλυσης και το elite καρέ (ή το ίδιο γεγονός της elite ανάλυσης). Οι πολύ φαρδιές εικόνες (οι οθόνες μιας
 * ομάδας) μόνες τους σε όλο το πλάτος. Κάθε σειρά ολόκληρη σε μία σελίδα.
 */
function swimTcPhasesSection_(L, snapshots, row) {
  var g = L.g, cmp = L.cmp, W = 15;
  if (!snapshots.length) return row;
  var byId = {};
  L.phases.forEach(function (p) { byId[p.id] = p; });
  var kinds = {};
  snapshots.forEach(function (s) { var p = byId[s.phase]; if (p) kinds[p.kind] = true; });
  var title = kinds.turn && !kinds.start ? swimT_('Οι φάσεις της στροφής') : (kinds.start && !kinds.turn ? swimT_('Οι φάσεις της εκκίνησης') : swimT_('Οι φάσεις'));
  // Μόνο στιγμιότυπα του ίδιου είδους (μια προηγούμενη ανάλυση μόνο με στροφές δεν δίνει στήλη στις εκκινήσεις).
  var sameKind = function (x) { return !x.kind || kinds[x.kind]; };
  var hasPrev = !!(cmp.prev && cmp.prev.snapshots && cmp.prev.snapshots.some(sameKind));
  // Τα elite καρέ που ζευγάρωσε ο αναλυτής με ένα στιγμιότυπο (όπως πριν), ή τα στιγμιότυπα μιας elite ανάλυσης τεχνικής.
  var anyElite = snapshots.some(function (s) { return s.eliteFileId; }) || !!(cmp.elite && cmp.elite.snapshots && cmp.elite.snapshots.some(sameKind));
  var cols = 1 + (hasPrev ? 1 : 0) + (anyElite ? 1 : 0);
  var sectionDone = false;
  var section = function (r) {
    sectionDone = true;
    g.section(r, title, W);
    var note = cols === 1 ? swimT_('τα στιγμιότυπα σε κάθε γεγονός, με τα σχόλια') :
      swimT_('η ίδια στιγμή δίπλα-δίπλα') + ': ' + [hasPrev ? cmp.prev.label : '', L.nowLabel, anyElite ? 'elite' : ''].filter(function (x) { return x; }).join(' · ');
    g.set(r + 1, 1, note, { italic: true, size: 8, color: SWIM_COLORS.dim, fmt: '@' });
    g.merge(r + 1, 1, r + 1, W);
    return r + 2;
  };
  var timeOf = function (s) { return s ? swimTcTime_(s.t) : ''; };
  var nameOf = function (s) {
    return [s.phaseTitle || '', swimL_(s.event || ''), s.stage && s.stage !== s.event ? swimL_(s.stage) : ''].filter(function (x) { return x; }).join(' · ');
  };
  var r = row;
  if (cols === 1) {
    // Δύο ανά σειρά· μια φαρδιά εικόνα μόνη της σε όλο το πλάτος.
    var i = 0;
    while (i < snapshots.length) {
      var s0 = snapshots[i], wide0 = swimTcAspect_(s0) > SWIM_TC_WIDE;
      var group = wide0 ? [s0] : [s0];
      if (!wide0 && i + 1 < snapshots.length && swimTcAspect_(snapshots[i + 1]) <= SWIM_TC_WIDE) group.push(snapshots[i + 1]);
      i += group.length;
      r = swimKeep_(L, r, 'techPhase', true);
      if (!sectionDone) r = section(r);
      var cells = group.map(function (s) {
        return { fileId: s.fileId, lines: [[nameOf(s) || swimT_('Στιγμιότυπο'), timeOf(s)].filter(function (x) { return x; }).join(' · '), swimSnapshotText_(s)],
          color: SWIM_COLORS.title };
      });
      var next = swimTcImageRow_(L, r, cells, wide0 ? swimTcBoxes_(1, swimTcAspect_(s0)) : swimTcBoxes_(2), swimT_('(η εικόνα δεν έχει ανέβει ακόμη)'));
      swimKeepEnd_(L, 'techPhase', next - 1);
      r = next + 1;
    }
    return r;
  }
  snapshots.forEach(function (s, i) {
    var kind = byId[s.phase] ? byId[s.phase].kind : '';
    var cells = [];
    if (hasPrev) {
      var ps = swimTcMatchSnap_(cmp.prev.snapshots, s, kind);
      cells.push({ fileId: ps ? ps.fileId : '', aspect: swimTcAspect_(ps), color: SWIM_TC.prevText,
        lines: [cmp.prev.label + (ps && timeOf(ps) ? ' · ' + timeOf(ps) : ''), ps ? ps.comment : swimT_('χωρίς στιγμιότυπο σε αυτό το γεγονός')] });
    }
    cells.push({ fileId: s.fileId, aspect: swimTcAspect_(s), color: SWIM_TC.nowText, lines: [L.nowLabel, swimSnapshotText_(s)] });
    if (anyElite) {
      var ef = s.eliteFileId || '', el = s.eliteLabel || '', ec = s.eliteComment || '', ea = 16 / 9;
      if (!ef && cmp.elite && cmp.elite.snapshots && cmp.elite.snapshots.length) {
        var es = swimTcMatchSnap_(cmp.elite.snapshots, s, kind);
        if (es) { ef = es.fileId; el = cmp.elite.label; ec = es.comment; ea = swimTcAspect_(es); }
      }
      cells.push({ fileId: ef, aspect: ea, color: SWIM_TC.eliteText, lines: ['Elite' + (el ? ' · ' + el : ''), ef ? ec : swimT_('χωρίς elite καρέ')] });
    }
    var wide = cells.some(function (c) { return c.aspect > SWIM_TC_WIDE; });
    r = swimKeep_(L, r, 'techPhase', true);
    if (!sectionDone) r = section(r);
    g.set(r, 1, [nameOf(s) || swimT_('Στιγμιότυπο'), timeOf(s)].filter(function (x) { return x; }).join(' · '),
      { bold: true, color: SWIM_COLORS.titleText, bg: SWIM_COLORS.accentDark, size: 10, fmt: '@' });
    for (var c = 2; c <= W; c++) g.set(r, c, '', { bg: SWIM_COLORS.accentDark });
    g.merge(r, 1, r, W);
    g.rowHeights[r] = 22;
    var ir = r + 1;
    if (wide) {
      // Οι οθόνες μιας ομάδας: η μία κάτω από την άλλη, σε όλο το πλάτος· κάθε εικόνα ολόκληρη σε μία σελίδα (η πρώτη με τον τίτλο):
      // όλες μαζί μπορεί να μη χωρούν σε μία.
      cells.forEach(function (cell, k) {
        if (k > 0) {
          swimKeepEnd_(L, 'techPhase', ir - 1);
          ir = swimKeep_(L, ir, 'techPhase', true);
        }
        ir = swimTcImageRow_(L, ir, [cell], swimTcBoxes_(1, cell.aspect));
      });
    } else {
      ir = swimTcImageRow_(L, ir, cells, swimTcBoxes_(cells.length));
    }
    swimKeepEnd_(L, 'techPhase', ir - 1);
    r = ir + 1;
  });
  return r;
}

/**
 * Τα λάθη στο βίντεο (τα καρέ των αξιολογήσεων): δύο ανά σειρά (μια πολύ φαρδιά εικόνα μόνη της σε όλο το πλάτος), κάθε σειρά σε μία
 * σελίδα, με το σημείο, τη μέτρηση και τι να διορθώσει.
 */
function swimTcErrorFrames_(L, row) {
  var g = L.g, W = 15;
  var frames = [];
  L.evalList.forEach(function (e) { e.frames.forEach(function (f) { frames.push(f); }); });
  if (!frames.length) return row;
  var sizes = {};
  ((L.race.tech && L.race.tech.snapshots) || []).forEach(function (s) { if (s.fileId) sizes[s.fileId] = s; });
  var r = row, first = true, i = 0;
  while (i < frames.length) {
    var f0 = frames[i], wide0 = swimTcAspect_(sizes[f0.fileId]) > SWIM_TC_WIDE;
    var group = [f0];
    if (!wide0 && i + 1 < frames.length && swimTcAspect_(sizes[frames[i + 1].fileId]) <= SWIM_TC_WIDE) group.push(frames[i + 1]);
    i += group.length;
    r = swimKeep_(L, r, 'techErrors', true);
    if (first) {
      first = false;
      g.section(r, swimT_('Τα λάθη στο βίντεο'), W);
      g.set(r + 1, 1, swimT_('ο αριθμός είναι το σημείο της αξιολόγησης'), { italic: true, size: 8, color: SWIM_COLORS.dim, fmt: '@' });
      g.merge(r + 1, 1, r + 1, W);
      r += 2;
    }
    var cells = group.map(function (f) {
      return { fileId: f.fileId, color: '#C62828',
        lines: ['✗ ' + (f.n ? f.n + '. ' : '') + f.text + (f.measure ? ' · ' + f.measure : ''), f.cue ? '→ ' + f.cue : ''] };
    });
    var next = swimTcImageRow_(L, r, cells, wide0 ? swimTcBoxes_(1, swimTcAspect_(sizes[f0.fileId])) : swimTcBoxes_(2));
    swimKeepEnd_(L, 'techErrors', next - 1);
    r = next + 1;
  }
  return r;
}

/**
 * 2.17.0: η τεχνική ανάλυση της προπόνησης στη νέα μορφή (με σύγκριση)· SWIM_TECH_V2 = false: το report όπως ως την 2.16.6.
 */
var SWIM_TECH_V2 = true;

function swimBuildTechLayout_(race, analysis, extras, paging) {
  return SWIM_TECH_V2 ? swimBuildTechLayout2_(race, analysis, extras, paging) : swimBuildTechLayoutV1_(race, analysis, extras, paging);
}

/** Μόνο αξιολόγηση με στιγμιότυπα (χωρίς χρόνους): τα πλακίδια της αξιολόγησης, όπως από την 2.16.0. */
function swimTcEvalOnlyTiles_(L, row) {
  var g = L.g, evalList = L.evalList;
  var snapCount = swimTechSnapshotList_(L.race, L.phases).length;
  var tiles = [];
  if (evalList.length) {
    var good = 0, scored = 0, errs = 0, best = null;
    evalList.forEach(function (e) {
      if (e.scored) { good += e.good; scored += e.scoredCount; }
      errs += e.errors.length;
      if (e.level && e.level.level !== null && e.level.level !== undefined && (best === null || e.level.level < best)) best = e.level.level;
    });
    tiles.push({ cap: swimT_('ΑΞΙΟΛΟΓΗΣΕΙΣ'), val: evalList.length, fmt: SWIM_FMT.int, sub: swimTF_('{0} σημεία βαθμολογήθηκαν', scored), accent: true });
    if (scored) tiles.push({ cap: swimT_('ΣΩΣΤΑ (%)'), val: Math.round(100 * good / scored), fmt: SWIM_FMT.int, sub: swimTF_('{0} από {1}', good, scored) });
    tiles.push({ cap: swimT_('ΛΑΘΗ'), val: errs, fmt: SWIM_FMT.int, sub: swimT_('προς διόρθωση') });
    if (best !== null) tiles.push({ cap: swimT_('ΕΠΙΠΕΔΟ'), val: best, fmt: SWIM_FMT.int, sub: swimT_('1 = καλύτερο') });
  }
  if (snapCount) tiles.push({ cap: swimT_('ΣΤΙΓΜΙΟΤΥΠΑ'), val: snapCount, fmt: SWIM_FMT.int, sub: swimT_('με σχόλια') });
  if (!tiles.length) return row;
  tiles = tiles.slice(0, 7);
  var vals = [];
  tiles.forEach(function (t, i) {
    var c = 1 + 2 * i, bg = t.accent ? SWIM_COLORS.kpiDak : SWIM_COLORS.kpi;
    g.set(row, c, t.cap, { bold: true, size: 8, color: SWIM_COLORS.dim, bg: bg, align: 'center', wrap: true }); g.set(row, c + 1, '', { bg: bg }); g.merge(row, c, row, c + 1);
    g.set(row + 1, c, '', { bold: true, size: 20, color: t.accent ? SWIM_COLORS.dakText : SWIM_COLORS.title, bg: bg, align: 'center', fmt: t.fmt });
    g.set(row + 1, c + 1, '', { bg: bg }); g.merge(row + 1, c, row + 1, c + 1);
    g.set(row + 2, c, t.sub, { size: 8, color: SWIM_COLORS.dim, bg: bg, align: 'center', wrap: true }); g.set(row + 2, c + 1, '', { bg: bg }); g.merge(row + 2, c, row + 2, c + 1);
    vals.push(t.val, '');
  });
  L.layout.inputs.blocks.push({ r: row + 1, c: 1, values: [vals] });
  g.rowHeights[row] = 18; g.rowHeights[row + 1] = 34; g.rowHeights[row + 2] = 28; g.rowHeights[row + 3] = 10;
  return row + 4;
}

/**
 * Report τεχνικής ανάλυσης για βίντεο προπόνησης (2.17.0): πρώτα όλα τα νούμερα (ο μέσος όρος των προσπαθειών, με τη σύγκριση με
 * προηγούμενη ανάλυση του αθλητή και με elite όταν επιλέχθηκαν) και η ταχύτητα ανά τμήμα, μετά η αξιολόγηση (με το αποτέλεσμα της
 * προηγούμενης), οι φάσεις (τα στιγμιότυπα, δίπλα-δίπλα με τη σύγκριση) και τα λάθη στο βίντεο. Κάθε ενότητα όσο χρειάζεται: χωρίς
 * σύγκριση το report όπως πριν, με τις εικόνες ανά δύο σε όλο το πλάτος.
 */
function swimBuildTechLayout2_(race, analysis, extras, paging) {
  extras = extras || {};
  var L = { g: new SwimGrid_(), race: race, analysis: analysis, extras: extras, U: swimUnitLabel_(race), LAST: 15, WIDE: 15, paging: paging };
  var layout = { signature: '', grid: L.g, charts: [], images: [], inputs: { blocks: [] }, kpi: {}, technical: true, paging: paging };
  L.layout = layout;
  var g = L.g, W = 15;
  swimLayoutHeader_(L);
  L.phases = swimTechPhases_(race);
  L.means = { turn: swimTechMeans_(L.phases, 'turn'), start: swimTechMeans_(L.phases, 'start') };
  // Σε πισίνα γιαρδών οι ταχύτητες που βγαίνουν από αποστάσεις σε m/s.
  if (race.poolUnit === 'yd') ['turn', 'start'].forEach(function (k) {
    var v = L.means[k].values;
    ['vApproach', 'segOut', 'seg15', 'segAll'].forEach(function (x) { delete v[x]; });
    swimTechDerive_(v, k, 0.9144, swimPos_(race, 15));
  });
  L.cmp = extras.techCompare && typeof extras.techCompare === 'object' ? extras.techCompare : { prev: null, elite: null, levels: {} };
  if (!L.cmp.levels) L.cmp.levels = {};
  L.tcSig = [];
  L.evalList = swimTechEvalList_(race);
  var female = swimGenderCode_(race.gender) === 'F';
  L.athleteWord = female ? swimT_('Αθλήτρια') : swimT_('Αθλητής');
  L.sameWord = female ? swimT_('την ίδια αθλήτρια') : swimT_('τον ίδιο αθλητή');
  L.nowLabel = swimTcShortDate_(race.date) || swimT_('Σήμερα');
  if (L.cmp.prev && (!L.cmp.prev.label || L.cmp.prev.label === L.nowLabel)) L.cmp.prev.label = (L.cmp.prev.label || swimT_('Προηγούμενη')) + swimT_(' (πριν)');

  var starts = L.phases.filter(function (p) { return p.kind === 'start'; });
  var turns = L.phases.filter(function (p) { return p.kind === 'turn'; });
  var hasTimes = swimTechMetricsFor_(starts, 'start').length > 0 || swimTechMetricsFor_(turns, 'turn').length > 0;
  var what = starts.length && turns.length ? swimT_('Εκκινήσεις & στροφές') : (turns.length ? swimT_('Στροφές') : (starts.length ? swimT_('Εκκινήσεις') : ''));
  if (!hasTimes && (L.evalList.length || swimTechSnapshotList_(race, L.phases).length)) what = swimT_('Αξιολόγηση τεχνικής');
  g.set(1, 1, swimT_('Τεχνική ανάλυση (προπόνηση)') + (what ? ' · ' + what : ''));
  g.set(2, 1, swimT_('Κ.Ο.Ε. · Τεχνική ανάλυση με Kinovea'));
  g.rowHeights[1] = 42;

  var cur = 8;
  cur = swimTcCompareLine_(L, cur);
  cur = hasTimes ? swimTcTiles_(L, cur) : swimTcEvalOnlyTiles_(L, cur);

  // 2. (2.18.0) Ο πίνακας της εκκίνησης και της στροφής από το Kinovea, μεγάλος, μετά τα νούμερα. (2.18.2) Πριν από τα νούμερα όταν
  // μετά από αυτά δεν θα χωρούσε στην πρώτη σελίδα (πολλά νούμερα: μια ανοιχτή στροφή πρόσθιο με σύγκριση έβγαζε τον πίνακα μόνο του
  // στη 2η σελίδα): το αποφασίζει το πρώτο πέρασμα (swimPanelPastFirstPage_).
  var panels = {};
  var placePanels = function () {
    ['start', 'turn'].forEach(function (kind) {
      var next = swimTcPanel_(L, kind, cur);
      if (next !== cur) panels[kind] = true;
      cur = next;
    });
  };
  var panelsFirst = !!(paging && paging.panelsFirst);
  if (panelsFirst) placePanels();

  // 1. Όλα τα νούμερα (ανά είδος) και, με περισσότερες από μία προσπάθειες, οι τιμές κάθε προσπάθειας.
  cur = swimTcMainTable_(L, 'start', cur);
  cur = swimTcMainTable_(L, 'turn', cur);
  if (starts.length > 1) {
    var t1 = swimTechTable_(L, starts, 'start', cur, swimT_('Εκκινήσεις: τιμές ανά προσπάθεια (χρόνοι από το σήμα)'), null);
    if (t1) cur = t1.next;
  }
  if (turns.length > 1) {
    var t2 = swimTechTable_(L, turns, 'turn', cur, swimT_('Στροφές: τιμές ανά προσπάθεια (χρόνοι από την επαφή στον τοίχο)'), null);
    if (t2) cur = t2.next;
  }
  cur = swimTechLooseTable_(L, cur);
  if (!panelsFirst) placePanels();
  var anyPanel = panels.start || panels.turn;
  // Η ταχύτητα ανά τμήμα (γράφημα, πίνακας και Επίπεδα): χωρίς πίνακα εδώ, όπως πριν· με τον πίνακα μόνο με σύγκριση, μετά την
  // αξιολόγηση (ο πίνακας δείχνει ήδη την ταχύτητα κάθε τμήματος, όχι όμως την προηγούμενη ή το elite).
  var speedKinds = ['start', 'turn'].filter(function (kind) { return !panels[kind] || swimTcHasCompare_(L, kind); });
  if (!anyPanel) speedKinds.forEach(function (kind) { cur = swimTcSpeedBlock_(L, kind, cur); });
  // 3. Η αξιολόγηση (με το αποτέλεσμα της προηγούμενης), η πρόοδος και οι σημειώσεις: από την αρχή μιας σελίδας (2.18.0).
  if (L.evalList.length) cur = swimNewPage_(L, cur);
  var sectionWriter = function (title) { return function (r) { g.section(r, title, W); return r + 1; }; };
  cur = swimTechEvals_(L, cur, W, sectionWriter(swimT_('Αξιολόγηση τεχνικής')), { noFrames: true, noPrefix: true, prev: L.cmp.prev, nowLabel: L.nowLabel });
  var notes = race.tech && race.tech.values && race.tech.values.notes ? String(race.tech.values.notes) : '';
  if (notes) {
    cur = swimKeep_(L, cur, 'techNotesTitle');
    g.set(cur, 1, swimT_('Σημειώσεις'), { bold: true, color: SWIM_COLORS.title, size: 10, fmt: '@' });
    g.merge(cur, 1, cur, W);
    cur = swimTechNotes_(L, cur + 1, W);
    swimKeepEnd_(L, 'techNotesTitle', cur - 2);
  }
  if (anyPanel) speedKinds.forEach(function (kind) { cur = swimTcSpeedBlock_(L, kind, cur); });
  // 4. Οι φάσεις (τα στιγμιότυπα) και 5. τα λάθη στο βίντεο.
  cur = swimTcPhasesSection_(L, swimTechSnapshotList_(race, L.phases), cur);
  cur = swimTcErrorFrames_(L, cur);

  extras.tcSig = L.tcSig.join(',');
  layout.lastRow = Math.max(cur + 2, g.maxRow + 1);
  layout.lastCol = W;
  layout.T0 = null;
  layout.kpi.finalTime = null;
  return layout;
}

// ---------------------------------------------------------------------------------------------
// Τιμές εισόδου (pure): ποια κελιά γράφουμε σε κάθε ενημέρωση
// ---------------------------------------------------------------------------------------------

function swimValueOrBlank_(v, digits) {
  if (v === null || v === undefined || !isFinite(v)) return '';
  return swimFixed_(v, digits);
}

function swimHeaderValues_(race) {
  var styleName = swimStyleName_(race.style) || race.style;
  var unit = swimUnitLabel_(race);
  var dist = race.relay ? '4x' + (race.distance / 4) : String(race.distance);
  // Η φάση (π.χ. «Τελικός») και η κατηγορία («Γυναικών») έρχονται στα ελληνικά: στη γλώσσα του report (swimL_).
  var eventLine = race.kind === 'training'
    ? [SWIM_TECH_V2 ? '' : swimT_('Τεχνική ανάλυση (προπόνηση)'), styleName, swimT_('Πισίνα ') + swimPoolLabel_(race, true)]
      .filter(function (x) { return x; }).join(' · ')
    : [dist + unit + ' ' + styleName + (race.relay ? swimT_(' (σκυταλοδρομία)') : '') + (race.relayLeg ? swimT_(' (σκέλος σκυταλοδρομίας)') : ''),
      swimT_('Πισίνα ') + swimPoolLabel_(race, true), swimL_(race.round), race.dq ? swimT_('Ακύρωση (DQ)') : '']
      .filter(function (x) { return x; }).join(' · ');
  return {
    athlete: (race.athlete || '') + (race.lane ? swimTF_('  (Διάδρομος {0})', race.lane) : ''),
    eventLine: eventLine,
    clubLine: [race.club, race.athleteId ? swimT_('Μητρώο ') + race.athleteId : '', swimL_(race.category), race.birthYear]
      .filter(function (x) { return x; }).join(' · '),
    compLine: [race.competition, race.location, race.date].filter(function (x) { return x; }).join(' · ')
  };
}

function swimInputPlan_(race, analysis, layout) {
  // blocks: τιμές της τεχνικής ανάλυσης και κείμενα, γράφονται πάντα (και κενές) σε ορθογώνια τμήματα.
  var plan = { columns: [], patches: [], blocks: (layout.inputs.blocks || []).slice() };
  var rows = analysis.rows;

  var hv = swimHeaderValues_(race);
  (layout.inputs.header || []).forEach(function (h) {
    var v = hv[h.key];
    if (v !== null && v !== undefined && String(v) !== '') plan.patches.push({ r: h.r, c: h.c, v: v });
  });
  if (layout.technical) return plan;

  plan.columns.push({ col: layout.inputs.times.col, row: layout.inputs.times.row, values: rows.map(function (r) { return swimValueOrBlank_(r.t, 3); }) });
  if (race.strokes.length) {
    plan.columns.push({ col: layout.inputs.strokes.col, row: layout.inputs.strokes.row, values: rows.map(function (r) { return swimValueOrBlank_(r.strokes, 2); }) });
  } else if (race.segmentStrokes) {
    // Αναλύσεις της βιβλιοθήκης: οι χεριές ανά τμήμα όπως γράφτηκαν στο Excel.
    plan.columns.push({ col: layout.inputs.strokes.col, row: layout.inputs.strokes.row, values: rows.map(function (r) { return swimValueOrBlank_(r.strokes, 2); }) });
  }
  // 2.11.0: η συχνότητα κάθε τμήματος (στήλη I): ο τύπος με τη συχνότητα από τους χρόνους των χεριών αυτής της ανάλυσης (χωρίς
  // χρόνους χεριών ο τύπος του report μένει όπως είναι).
  var srIn = layout.inputs.sr;
  if (srIn && race.strokes.length) {
    plan.columns.push({ col: srIn.col, row: srIn.row, values: rows.map(function (r, i) { return r.isFree && i > 0 ? swimSrFormula_(srIn.row + i, r) : ''; }) });
  }

  var m = race.manual || {};
  // 2.15.0: η απόσταση κάτω από το νερό της εκκίνησης που εκτιμήθηκε από τους χρόνους (όχι μετρημένη).
  var startEstimated = SWIM_STRICT_VALUES && !!m.underwaterEstimated;
  var startDist = swimNum_(m.underwaterDist);
  var startB = swimNum_(m.underwaterTime) !== null ? swimNum_(m.underwaterTime) : analysis.start.underwaterTime;
  var startAuto = {
    blockTime: analysis.start.blockTime,
    entryTime: analysis.start.entryTime,
    underwaterTime: analysis.start.underwaterTime,
    kicks: analysis.start.kicks,
    flightTime: analysis.start.flightTime,
    signalBreakoutVel: startDist !== null && !startEstimated && startB !== null && startB > 0 ? startDist * (race.k || 1) / startB : null
  };
  layout.inputs.start.forEach(function (s) {
    var v = s.kind === 'auto' ? startAuto[s.key] : swimNum_(m[s.key]);
    if (s.kind === 'auto' && swimNum_(m[s.key]) !== null) v = swimNum_(m[s.key]); // χειροκίνητη τιμή υπερισχύει
    // 2.15.0: η εκτίμηση γράφεται ως κείμενο με ≈ (δεν είναι μέτρηση και δεν μπαίνει σε τύπους).
    if (startEstimated && s.key === 'underwaterDist' && v !== null && v !== undefined) {
      plan.patches.push({ r: s.r, c: s.c, v: '≈' + swimFixed_(v, 1) });
      return;
    }
    if (v !== null && v !== undefined) plan.patches.push({ r: s.r, c: s.c, v: swimFixed_(v, 3) });
    else if (SWIM_STRICT_VALUES && s.kind === 'auto') plan.patches.push({ r: s.r, c: s.c, v: '' });   // η τιμή δεν υπάρχει πια
    // 2.15.0: μια εκτίμηση (≈) του προγράμματος που δεν υπάρχει πια σβήνεται· ό,τι γράφτηκε με το χέρι στο φύλλο μένει.
    else if (SWIM_STRICT_VALUES && s.key === 'underwaterDist') plan.patches.push({ r: s.r, c: s.c, v: '', ifEstimate: true });
  });

  var manualTurns = m.turns || {};
  layout.inputs.turns.forEach(function (t) {
    var a = null;
    analysis.turns.forEach(function (x) { if (x.wall === t.wall) a = x; });
    var mt = manualTurns[String(t.wall)] || {};
    var turnTime = swimNum_(mt.turnTime) !== null ? swimNum_(mt.turnTime) : (a ? a.turnTime : null);
    var uwDist = swimNum_(mt.underwaterDist);
    var uwTime = swimNum_(mt.underwaterTime) !== null ? swimNum_(mt.underwaterTime) : (a ? a.underwaterTime : null);
    var kicks = swimNum_(mt.kicks) !== null ? swimNum_(mt.kicks) : (a ? a.kicks : null);
    var gap = a ? a.lastStrokeGap : null;
    var uwSpeed = swimNum_(mt.uwSpeed);
    var bo15Speed = swimNum_(mt.bo15Speed);
    // 2.21.0: οι στήλες από το SWIM_TURN_COL (οι στροφές με τη σειρά των γεγονότων).
    var TC = SWIM_TURN_COL;
    if (SWIM_STRICT_VALUES) {
      // 2.15.0: κάθε κελί του προγράμματος γράφεται κάθε φορά, και κενό όταν η τιμή δεν υπάρχει πια (π.χ. διαγράφηκε η αποκόλληση).
      plan.patches.push({ r: t.r, c: TC.turnTime, v: swimValueOrBlank_(turnTime, 3) });
      if (uwDist !== null) plan.patches.push({ r: t.r, c: TC.uwDist, v: mt.underwaterEstimated ? '≈' + swimFixed_(uwDist, 1) : uwDist });
      else plan.patches.push({ r: t.r, c: TC.uwDist, v: '', ifEstimate: true });
      plan.patches.push({ r: t.r, c: TC.uwTime, v: swimValueOrBlank_(uwTime, 3) });
      plan.patches.push({ r: t.r, c: TC.kicks, v: kicks !== null && kicks !== undefined ? kicks : '' });
      plan.patches.push({ r: t.r, c: TC.gap, v: swimValueOrBlank_(gap, 3) });
      if (SWIM_TURN_UW_SPEED) plan.patches.push({ r: t.r, c: TC.uwSpeed, v: swimValueOrBlank_(uwSpeed, 3) });
      plan.patches.push({ r: t.r, c: TC.bo15, v: swimValueOrBlank_(bo15Speed, 3) });
    } else {
      if (turnTime !== null) plan.patches.push({ r: t.r, c: TC.turnTime, v: swimFixed_(turnTime, 3) });
      if (uwDist !== null) plan.patches.push({ r: t.r, c: TC.uwDist, v: uwDist });
      if (uwTime !== null) plan.patches.push({ r: t.r, c: TC.uwTime, v: swimFixed_(uwTime, 3) });
      if (kicks !== null) plan.patches.push({ r: t.r, c: TC.kicks, v: kicks });
      if (gap !== null) plan.patches.push({ r: t.r, c: TC.gap, v: swimFixed_(gap, 3) });
      if (SWIM_TURN_UW_SPEED && uwSpeed !== null) plan.patches.push({ r: t.r, c: TC.uwSpeed, v: swimFixed_(uwSpeed, 3) });
      if (bo15Speed !== null) plan.patches.push({ r: t.r, c: TC.bo15, v: swimFixed_(bo15Speed, 3) });
    }
  });

  var fr = layout.inputs.finish.r;
  var gapF = swimNum_(m.finishLastStrokeTime) !== null ? swimNum_(m.finishLastStrokeTime) : analysis.finish.lastStrokeGap;
  if (gapF !== null) plan.patches.push({ r: fr, c: 4, v: swimFixed_(gapF, 3) });
  else if (SWIM_STRICT_VALUES) plan.patches.push({ r: fr, c: 4, v: '' });
  if (swimNum_(m.finishLastStrokeDist) !== null) plan.patches.push({ r: fr, c: 5, v: swimNum_(m.finishLastStrokeDist) });

  return plan;
}

// ---------------------------------------------------------------------------------------------
// Rendering (Apps Script)
// ---------------------------------------------------------------------------------------------

function swimRenderLayout_(sheet, layout) {
  var g = layout.grid;
  sheet.getCharts().forEach(function (ch) { sheet.removeChart(ch); });
  // (2.16.6) Οι εικόνες του layout (στιγμιότυπα, elite καρέ, γραφικά) μένουν στο φύλλο και πηγαίνουν στη νέα τους θέση: δεν κατεβαίνουν
  // ξανά από το Drive σε κάθε ανακατασκευή (π.χ. σε κάθε βαθμολογία της αξιολόγησης). Οι άλλες (γραφήματα) φεύγουν όπως πριν.
  var pool = {};
  try {
    sheet.getImages().forEach(function (im) {
      var id = swimLayoutImageId_(im);
      if (id) (pool[id] = pool[id] || []).push(im);
      else im.remove();
    });
  } catch (e) { /* παλιότερο Apps Script */ }
  sheet.clear();
  sheet.getRange(1, 1, sheet.getMaxRows(), sheet.getMaxColumns()).breakApart();

  var nr = Math.max(g.maxRow, layout.lastRow);
  var nc = Math.max(g.maxCol, layout.lastCol);
  if (sheet.getMaxRows() < nr) sheet.insertRowsAfter(sheet.getMaxRows(), nr - sheet.getMaxRows());
  if (sheet.getMaxColumns() < nc) sheet.insertColumnsAfter(sheet.getMaxColumns(), nc - sheet.getMaxColumns());

  var values = [], byFormat = {}, bgs = [], weights = [], styles = [], colors = [], sizes = [], aligns = [], wraps = [], valigns = [];
  for (var r = 1; r <= g.maxRow; r++) {
    var vr = [], br = [], wr = [], sr = [], cr = [], zr = [], ar = [], wrp = [], vl = [];
    for (var c = 1; c <= nc; c++) {
      var cell = g.get(r, c) || {};
      vr.push(cell.v === undefined || cell.v === null ? '' : cell.v);
      if (cell.fmt) (byFormat[cell.fmt] = byFormat[cell.fmt] || []).push(swimA1_(r, c));
      br.push(cell.bg || '#ffffff');
      wr.push(cell.bold ? 'bold' : 'normal');
      sr.push(cell.italic ? 'italic' : 'normal');
      cr.push(cell.color || SWIM_COLORS.text);
      zr.push(swimFontSize_(cell.size));
      ar.push(cell.align || 'left');
      wrp.push(!!cell.wrap);
      vl.push(cell.valign || 'middle');
    }
    values.push(vr); bgs.push(br); weights.push(wr); styles.push(sr); colors.push(cr); sizes.push(zr); aligns.push(ar); wraps.push(wrp); valigns.push(vl);
  }

  // Μορφές αριθμών πριν από τις τιμές (π.χ. "15-25" ως κείμενο, όχι ημερομηνία).
  Object.keys(byFormat).forEach(function (fmt) {
    sheet.getRangeList(byFormat[fmt]).setNumberFormat(fmt);
  });
  var range = sheet.getRange(1, 1, g.maxRow, nc);
  range.setFontFamily(SWIM_FONT);
  range.setValues(values);
  range.setBackgrounds(bgs);
  range.setFontWeights(weights);
  range.setFontStyles(styles);
  range.setFontColors(colors);
  range.setFontSizes(sizes);
  range.setHorizontalAlignments(aligns);
  range.setWraps(wraps);
  range.setVerticalAlignments(valigns);

  g.merges.forEach(function (m) {
    sheet.getRange(m[0], m[1], m[2] - m[0] + 1, m[3] - m[1] + 1).merge();
  });
  // (2.16.6) Τα πλαίσια όλα μαζί (ένα αίτημα αντί για ένα ανά πίνακα).
  var boxes = g.boxes.map(function (b) { return swimA1_(b[0], b[1]) + ':' + swimA1_(b[2], b[3]); });
  if (boxes.length) {
    try {
      sheet.getRangeList(boxes).setBorder(true, true, true, true, true, true, SWIM_COLORS.border, SpreadsheetApp.BorderStyle.SOLID);
    } catch (e) {
      g.boxes.forEach(function (b) {
        sheet.getRange(b[0], b[1], b[2] - b[0] + 1, b[3] - b[1] + 1)
          .setBorder(true, true, true, true, true, true, SWIM_COLORS.border, SpreadsheetApp.BorderStyle.SOLID);
      });
    }
  }
  // Σταθερό ύψος σε κάθε γραμμή, ακριβώς όπως στο layout: οι σελίδες του PDF πέφτουν εκεί που υπολογίστηκαν.
  var from = 1, height = swimRowHeight_(g, 1);
  for (var hr = 2; hr <= nr + 1; hr++) {
    var h = hr <= nr ? swimRowHeight_(g, hr) : -1;
    if (h !== height) {
      swimForceRowHeights_(sheet, from, hr - from, height);
      from = hr;
      height = h;
    }
  }

  for (var cc = 1; cc <= Math.max(15, nc); cc++) sheet.setColumnWidth(cc, swimColumnWidth_(cc));
  sheet.setHiddenGridlines(true);
  sheet.setFrozenRows(0);

  // Τα γραφήματα μπαίνουν μετά τις τιμές (swimPlaceChartItems_): εικόνες του Kinovea ή γραφήματα του Google.
  var placed = { inserted: 0, kept: 0 };
  (layout.images || []).forEach(function (img) {
    var pos = img.x !== undefined ? swimColumnAt_(img.x) : { col: img.col, offset: 4 };
    var offsetY = img.offsetY === undefined ? 4 : img.offsetY;
    try {
      var im = swimMoveLayoutImage_(sheet, pool[img.fileId], img.row, pos.col, pos.offset, offsetY);
      if (im) {
        placed.kept++;
      } else {
        var blob = DriveApp.getFileById(img.fileId).getBlob();
        im = sheet.insertImage(blob, pos.col, img.row, pos.offset, offsetY);
        try { im.setAltTextTitle(SWIM_LAYOUT_IMAGE + img.fileId); } catch (e4) { /* παλιότερο Apps Script */ }
        placed.inserted++;
      }
      var w = img.width, h = img.height;
      if (img.fit) {
        // Ολόκληρη η εικόνα μέσα στο πλαίσιο, με τις αναλογίες της, στο κέντρο του.
        var w0 = swimImageSize_(im, 'Width'), h0 = swimImageSize_(im, 'Height');
        if (w0 > 0 && h0 > 0) {
          var s = Math.min(img.width / w0, img.height / h0);
          w = Math.max(1, Math.round(w0 * s));
          h = Math.max(1, Math.round(h0 * s));
          var centered = swimColumnAt_((img.x || 0) + Math.round((img.width - w) / 2));
          im.setAnchorCell(sheet.getRange(img.row, centered.col)).setAnchorCellXOffset(centered.offset);
        }
      }
      im.setWidth(w).setHeight(h);
    } catch (e) {
      sheet.getRange(img.row, pos.col).setValue(swimT_('(δεν βρέθηκε η εικόνα στο Drive)'));
    }
  });
  // Όσες εικόνες δεν χρειάζονται πια (ένα στιγμιότυπο που σβήστηκε).
  Object.keys(pool).forEach(function (id) {
    pool[id].forEach(function (im) { try { im.remove(); } catch (e) { /* τίποτα */ } });
  });
  return placed;
}

/** (2.16.6) Ο τίτλος (alt text) μιας εικόνας του layout: μαζί με το id του αρχείου της στο Drive. */
var SWIM_LAYOUT_IMAGE = 'swim-image:';

/** Το id του αρχείου μιας εικόνας του layout που μπήκε από τη 2.16.6, αλλιώς ''. */
function swimLayoutImageId_(im) {
  var title = '';
  try { title = String(im.getAltTextTitle() || ''); } catch (e) { return ''; }
  return title.indexOf(SWIM_LAYOUT_IMAGE) === 0 ? title.substring(SWIM_LAYOUT_IMAGE.length) : '';
}

/**
 * Μια εικόνα του ίδιου αρχείου που ήταν ήδη στο φύλλο, στη νέα της θέση (null: καμία, ή δεν μετακινείται: μπαίνει ξανά από το Drive).
 */
function swimMoveLayoutImage_(sheet, list, row, col, offsetX, offsetY) {
  while (list && list.length) {
    var im = list.shift();
    try {
      im.setAnchorCell(sheet.getRange(row, col)).setAnchorCellXOffset(offsetX).setAnchorCellYOffset(offsetY);
      return im;
    } catch (e) {
      try { im.remove(); } catch (e2) { /* τίποτα */ }
    }
  }
  return null;
}

// ---------------------------------------------------------------------------------------------
// Γραφήματα: εικόνες του Kinovea (με τα γραφικά του βίντεο) ή, όσο δεν υπάρχουν, γραφήματα του Google
//
// Το PDF του Google δεν σχεδιάζει τα περισσότερα γραφήματα του φύλλου (μόνο τον τίτλο τους). Γι' αυτό τα σχεδιάζει το
// Kinovea: το Apps Script του δίνει τις τιμές κάθε γραφήματος όπως είναι στο φύλλο (και με όσα διορθώθηκαν με το χέρι)
// μαζί με ένα hash τους· το Kinovea ανεβάζει τις εικόνες και τις στέλνει με το hash. Μια εικόνα μπαίνει στη θέση του
// γραφήματος μόνο όσο το hash είναι των τρεχουσών τιμών· αλλιώς μπαίνει το γράφημα του Google (σωστές τιμές πάντα).
// ---------------------------------------------------------------------------------------------

/** Αλλάζει όταν αλλάζει το τι στέλνεται για κάθε γράφημα: όλες οι εικόνες ξανασχεδιάζονται. */
var SWIM_CHART_DATA_VERSION = 1;

/** "G20:I25" → { r1: 20, c1: 7, r2: 25, c2: 9 }. */
function swimA1Box_(a1) {
  var m = /^([A-Z]+)(\d+)(?::([A-Z]+)(\d+))?$/.exec(String(a1 || ''));
  if (!m) return null;
  var col = function (s) { var n = 0; for (var i = 0; i < s.length; i++) n = n * 26 + s.charCodeAt(i) - 64; return n; };
  var r1 = Number(m[2]), c1 = col(m[1]);
  return { r1: r1, c1: c1, r2: m[3] ? Number(m[4]) : r1, c2: m[3] ? col(m[3]) : c1 };
}

/**
 * Οι τιμές κάθε γραφήματος από το φύλλο (μία ανάγνωση για όλα): { key, type, title, vTitle, v2Title, hTitle, stacked, width, colors,
 * height, categories: [κείμενο], series: [{ name, color, type ('line'|'bars'), axis (0|1), values: [αριθμός|null],
 * texts: [κείμενο όπως στο φύλλο] }], labelSeries: [δείκτες σειρών με τιμές πάνω στο γράφημα], hash }.
 */
function swimChartData_(sheet, specs) {
  if (!specs || !specs.length) return [];
  var boxes = specs.map(function (spec) { return (spec.ranges || []).map(swimA1Box_); });
  var maxR = 1, maxC = 1;
  boxes.forEach(function (list) {
    list.forEach(function (b) { if (b) { maxR = Math.max(maxR, b.r2); maxC = Math.max(maxC, b.c2); } });
  });
  var block = sheet.getRange(1, 1, maxR, maxC);
  var values = block.getValues(), texts = block.getDisplayValues();
  var at = function (grid, r, c) { var row = grid[r - 1]; return row ? row[c - 1] : ''; };

  return specs.map(function (spec, i) {
    var list = boxes[i], dom = list[0];
    var out = {
      key: spec.key, type: spec.type, title: spec.title || '', vTitle: spec.vTitle || '', v2Title: spec.v2Title || '', hTitle: spec.hTitle || '',
      stacked: !!spec.stacked, width: spec.width || SWIM_PAIR.width, height: spec.height || SWIM_CHART_H,
      // Τα χρώματα όλα (στις πίτες ένα ανά κομμάτι), όπως του βίντεο.
      colors: (spec.colors || []).map(swimChartColor_), categories: [], series: [], labelSeries: []
    };
    if (!dom) return swimChartHashed_(out);
    var n = dom.r2 - dom.r1 + 1;
    for (var r = 0; r < n; r++) out.categories.push(String(at(texts, dom.r1 + r, dom.c1)).trim());
    var k = 0;
    for (var j = 1; j < list.length; j++) {
      var b = list[j];
      if (!b) continue;
      for (var c = b.c1; c <= b.c2; c++, k++) {
        var vals = [], labels = [];
        for (var x = 0; x < n; x++) {
          var v = at(values, b.r1 + x, c);
          var num = typeof v === 'number' && isFinite(v) ? v : null;
          vals.push(num);
          labels.push(num === null ? '' : String(at(texts, b.r1 + x, c)).trim());
        }
        var head = String(at(texts, b.r1 - 1, c) || '').trim();
        out.series.push({
          name: (spec.labels || [])[k] || (head && isNaN(Number(head)) ? head : ''),
          color: swimChartColor_((spec.colors || [])[k] || SWIM_COLORS.athlete),
          type: spec.type === 'line' || spec.type === 'radar' ? 'line' : (spec.type === 'combo' ? ((spec.seriesTypes || [])[k] || 'bars') : 'bars'),
          axis: (spec.secondAxis || []).indexOf(k) >= 0 ? 1 : 0,
          values: vals,
          texts: labels
        });
      }
    }
    if (!spec.noLabels && n <= 16) out.labelSeries = swimChartLabelSeries_(spec);
    return swimChartHashed_(out);
  });
}

function swimChartHashed_(data) {
  data.hash = swimHash_(SWIM_CHART_DATA_VERSION + '|' + JSON.stringify(data));
  return data;
}

/**
 * Τα γραφήματα στις θέσεις τους (μετά τις τιμές): η εικόνα του Kinovea όταν είναι σχεδιασμένη από τις τρέχουσες τιμές, αλλιώς
 * το γράφημα του Google. Αλλάζουν μόνο όταν άλλαξε κάτι (stored: η προηγούμενη θέση, από το ευρετήριο). Επιστρέφει
 * { data: οι τιμές όλων, missing: τα κλειδιά χωρίς εικόνα, placement: η νέα υπογραφή }.
 */
function swimPlaceChartItems_(sheet, layout, race, fresh, stored) {
  var specs = layout.charts || [];
  var data = swimChartData_(sheet, specs);
  var images = race.chartImages || {};
  var items = specs.map(function (spec, i) {
    var im = images[spec.key];
    var it = { spec: spec, fileId: im && data[i] && im.hash === data[i].hash ? im.fileId : '' };
    if (SWIM_PDF_CHARTS) {
      // 2.9.5: ένα γράφημα χωρίς καμία τιμή (π.χ. χωρίς χεριές) δεν μπαίνει ούτε ζητιέται από το Kinovea: στο PDF κενός χώρος,
      // όχι ένα κουτί μόνο με τον τίτλο. Μια εικόνα του Kinovea για άλλες τιμές (άλλαξαν μετά το σχέδιό της): stale.
      it.none = !swimChartHasValues_(data[i]);
      it.stale = !it.fileId && !it.none && !!im;
    }
    return it;
  });
  var signature = function () {
    return swimHash_(JSON.stringify(items.map(function (it) {
      return [it.spec.key, it.spec.row, it.spec.col, it.spec.offsetX || 0, it.spec.width, it.spec.height, it.none ? 'none' : it.fileId];
    })));
  };
  var placement = signature();
  if (fresh || placement !== stored) {
    if (!fresh) swimRemoveChartItems_(sheet, specs);
    items.forEach(function (it) {
      if (it.none) return;
      if (it.fileId && swimInsertChartImage_(sheet, it.spec, it.fileId)) return;
      it.fileId = '';
      swimInsertEmbeddedChart_(sheet, it.spec);
    });
    placement = signature();
  }
  var keys = function (f) { return items.filter(f).map(function (it) { return it.spec.key; }); };
  return {
    data: data,
    missing: keys(function (it) { return !it.fileId && !it.none; }),
    stale: keys(function (it) { return it.stale && !it.fileId; }),
    placement: placement
  };
}

/** (2.9.5) Έχει το γράφημα έστω και μία τιμή (αριθμό) σε κάποια σειρά του; */
function swimChartHasValues_(data) {
  return !!data && (data.series || []).some(function (s) {
    return (s.values || []).some(function (v) { return typeof v === 'number' && isFinite(v); });
  });
}

/** Πόσο κρατά η σημείωση ότι τα γραφήματα ενός αγώνα ζητήθηκαν ξανά (s): μέσα σε αυτό τον χρόνο όχι δεύτερη φορά. */
var SWIM_CHARTS_AGAIN_TIME = 600;

/**
 * (2.9.5) Μπορεί το PDF να ζητήσει ξανά από το Kinovea τα γραφήματα με εικόνα για παλιότερες τιμές; Μία φορά ανά αγώνα μέσα σε
 * SWIM_CHARTS_AGAIN_TIME (στην προσωρινή μνήμη του script), ώστε να μη γίνει ποτέ κύκλος χωρίς τέλος· χωρίς τη μνήμη, όχι.
 */
function swimChartsAgain_(raceId) {
  if (!SWIM_PDF_CHARTS) return false;
  var cache = null;
  try { cache = CacheService.getScriptCache(); } catch (e) { cache = null; }
  if (!cache) return false;
  try {
    var key = 'swimChartsAgain|' + swimHash_(String(raceId));
    if (cache.get(key)) return false;
    cache.put(key, '1', SWIM_CHARTS_AGAIN_TIME);
    return true;
  } catch (e2) {
    return false;
  }
}

/** Το γράφημα του Google στη θέση του (ένα γράφημα που δεν υποστηρίζεται, π.χ. radar, δοκιμάζεται ως γραμμή). */
function swimInsertEmbeddedChart_(sheet, spec) {
  try {
    swimInsertChart_(sheet, spec);
  } catch (e) {
    if (spec.type === 'radar') {
      try { var alt = JSON.parse(JSON.stringify(spec)); alt.type = 'line'; swimInsertChart_(sheet, alt); } catch (e2) { /* παράλειψη */ }
    }
  }
}

/** Η εικόνα του Kinovea στη θέση και στο μέγεθος του γραφήματος. false αν δεν μπήκε (π.χ. σβήστηκε από το Drive). */
function swimInsertChartImage_(sheet, spec, fileId) {
  var im = null;
  try {
    var blob = DriveApp.getFileById(fileId).getBlob();
    im = sheet.insertImage(blob, spec.col, spec.row, spec.offsetX || 0, spec.offsetY || 0);
    im.setWidth(spec.width).setHeight(spec.height);
  } catch (e) {
    try { if (im) im.remove(); } catch (e2) { /* τίποτα */ }
    return false;
  }
  try { im.setAltTextTitle('swim-chart:' + spec.key); } catch (e3) { /* παλιότερο Apps Script */ }
  return true;
}

/** Βγάζει από το φύλλο τα γραφήματα και τις εικόνες τους (με τον τίτλο swim-chart ή στη θέση ενός γραφήματος). */
function swimRemoveChartItems_(sheet, specs) {
  sheet.getCharts().forEach(function (ch) { try { sheet.removeChart(ch); } catch (e) { /* τίποτα */ } });
  var at = {};
  specs.forEach(function (s) { at[s.row + ':' + s.col] = true; });
  var images = [];
  try { images = sheet.getImages(); } catch (e) { return; }
  images.forEach(function (im) {
    var title = '', where = '';
    try { title = String(im.getAltTextTitle() || ''); } catch (e) { /* χωρίς τίτλο */ }
    try { var a = im.getAnchorCell(); where = a.getRow() + ':' + a.getColumn(); } catch (e2) { /* χωρίς θέση */ }
    if (title.indexOf('swim-chart:') === 0 || at[where]) {
      try { im.remove(); } catch (e3) { /* τίποτα */ }
    }
  });
}

/** Το φυσικό πλάτος / ύψος μιας εικόνας πάνω από τα κελιά (px). */
function swimImageSize_(im, what) {
  try { return Number(im['getInherent' + what]()); } catch (e) { /* παλιότερο Apps Script */ }
  try { return Number(im['get' + what]()); } catch (e2) { return 0; }
}

/** Σταθερό ύψος γραμμών, ακόμη κι αν το κείμενο θα ήθελε περισσότερο (όπως το layout υπολόγισε τις σελίδες). */
function swimForceRowHeights_(sheet, row, n, height) {
  if (n <= 0) return;
  if (typeof sheet.setRowHeightsForced === 'function') sheet.setRowHeightsForced(row, n, height);
  else sheet.setRowHeights(row, n, height);
}

/**
 * Οι ρυθμίσεις ενός γραφήματος. Η περιοχή του γραφήματος (chartArea) σε px: με ποσοστά (π.χ. '74%') η οθόνη το
 * δείχνει σωστά, αλλά το PDF του Google σχεδίαζε μόνο τον τίτλο (χωρίς άξονες, γραμμές και υπόμνημα).
 */
function swimChartOptions_(spec) {
  var text = { fontName: SWIM_FONT, fontSize: 12, color: SWIM_COLORS.dim };
  var o = {
    title: spec.title,
    titleTextStyle: { fontName: SWIM_FONT, fontSize: 14, bold: true, color: SWIM_COLORS.title },
    width: spec.width,
    height: spec.height,
    fontName: SWIM_FONT,
    backgroundColor: '#FFFFFF',
    legend: { position: spec.type === 'pie' ? 'right' : 'bottom', textStyle: text },
    useFirstColumnAsDomain: true
  };
  var twoAxes = !!(spec.secondAxis && spec.secondAxis.length);
  if (spec.type !== 'pie') {
    var left = 70, right = twoAxes ? 70 : 24, top = 48, bottom = 72;
    o.chartArea = { left: left, top: top, width: Math.max(120, spec.width - left - right), height: Math.max(90, spec.height - top - bottom) };
  }
  if (spec.colors) o.colors = spec.colors.map(swimChartColor_);
  if (spec.type === 'line') { o.pointSize = 6; o.lineWidth = 3; o.curveType = 'none'; o.interpolateNulls = true; }
  if (spec.type === 'combo') o.seriesType = 'bars';
  if (spec.stacked) o.isStacked = true;
  if (spec.type === 'pie') { o.pieHole = 0.45; o.pieSliceTextStyle = { fontName: SWIM_FONT, fontSize: 12, color: '#FFFFFF' }; }

  var series = {};
  var get = function (i) { series[i] = series[i] || {}; return series[i]; };
  (spec.labels || []).forEach(function (l, i) { get(i).labelInLegend = l; });
  (spec.seriesTypes || []).forEach(function (t, i) { get(i).type = t; });
  (spec.secondAxis || []).forEach(function (i) { get(i).targetAxisIndex = 1; });
  // Οι τιμές πάνω στη σειρά του αθλητή (όταν τα σημεία είναι λίγα), ώστε το γράφημα να διαβάζεται και τυπωμένο (2.5). Όχι από την
  // 2.9.5 (SWIM_PDF_CHARTS, εκτός αν τις ζητά το spec: ο έλεγχος από το μενού): με αυτές το Google σχεδίαζε στο PDF και στην εικόνα
  // του γραφήματος (getAs) μόνο τον τίτλο· στα PDF 2.5–2.9.4 σωζόταν μόνο η «Σύνθεση αγώνα», η πίτα χωρίς τιμές πάνω της (όπως με
  // την περιοχή σε % ως την 2.2.1). Οι εικόνες του Kinovea έχουν τις τιμές τους (labelSeries).
  if (!spec.noLabels && (!SWIM_PDF_CHARTS || spec.dataLabels)) swimChartLabelSeries_(spec).forEach(function (i) { get(i).dataLabel = 'value'; });
  if (Object.keys(series).length) o.series = series;

  if (spec.type !== 'pie') {
    var axis = function (title) { return { title: title || '', textStyle: text, titleTextStyle: { fontName: SWIM_FONT, fontSize: 12, italic: false, color: SWIM_COLORS.dim }, gridlines: { color: '#E6ECF2' } }; };
    o.vAxes = { 0: axis(spec.vTitle) };
    if (twoAxes) o.vAxes[1] = axis(spec.v2Title);
    o.hAxis = { title: spec.hTitle || '', textStyle: text, titleTextStyle: { fontName: SWIM_FONT, fontSize: 12, italic: false, color: SWIM_COLORS.dim } };
  }
  return o;
}

/**
 * Οι σειρές με τις τιμές τους πάνω στο γράφημα: του αθλητή («Αγώνας»/«Αθλητής», αλλιώς η πρώτη), σε γραμμές και στήλες
 * με έως 16 σημεία. Όχι στις πίτες και στο radar.
 */
function swimChartLabelSeries_(spec) {
  if (spec.type !== 'line' && spec.type !== 'column' && spec.type !== 'combo') return [];
  var m = /^[A-Z]+(\d+):[A-Z]+(\d+)$/.exec(String((spec.ranges || [])[0] || ''));
  var points = m ? Number(m[2]) - Number(m[1]) + 1 : 0;
  if (!points || points > 16) return [];
  var labels = spec.labels || [];
  var i = labels.indexOf(swimT_('Αγώνας'));
  if (i < 0) i = labels.indexOf(swimT_('Αθλητής'));
  return [i >= 0 ? i : 0];
}

function swimChartBuilder_(sheet, type) {
  var builder = sheet.newChart();
  if (type === 'line') return builder.asLineChart();
  if (type === 'column') return builder.asColumnChart();
  if (type === 'combo') return builder.asComboChart();
  if (type === 'pie') return builder.asPieChart();
  if (type === 'radar') return builder.setChartType(Charts.ChartType.RADAR);
  return builder;
}

function swimInsertChart_(sheet, spec, options) {
  var make = function (opts) {
    var builder = swimChartBuilder_(sheet, spec.type);
    spec.ranges.forEach(function (a1) { builder.addRange(sheet.getRange(a1)); });
    if (spec.transpose) builder.setTransposeRowsAndColumns(true);
    // 2.9.5: και οι τιμές σε κρυμμένες γραμμές ή στήλες (αν κρυφτεί μέρος του φύλλου, το γράφημα δεν αδειάζει).
    if (SWIM_PDF_CHARTS) {
      try { builder.setHiddenDimensionStrategy(Charts.ChartHiddenDimensionStrategy.SHOW_BOTH); } catch (e0) { /* παλιότερο Apps Script */ }
    }
    Object.keys(opts).forEach(function (k) { builder.setOption(k, opts[k]); });
    builder.setPosition(spec.row, spec.col, spec.offsetX || 0, spec.offsetY || 0);
    return builder.build();
  };
  var o = options || swimChartOptions_(spec);
  var chart;
  try {
    chart = make(o);
  } catch (e) {
    // Χωρίς τις τιμές πάνω στις σειρές, αν αυτό το γράφημα δεν τις δέχεται.
    if (options || spec.noLabels) throw e;
    var plain = JSON.parse(JSON.stringify(spec));
    plain.noLabels = true;
    chart = make(swimChartOptions_(plain));
  }
  sheet.insertChart(chart);
}

function swimWriteInputs_(sheet, race, analysis, layout) {
  var plan = swimInputPlan_(race, analysis, layout);
  plan.columns.forEach(function (col) {
    if (!col.values.length) return;
    sheet.getRange(col.row, col.col, col.values.length, 1).setValues(col.values.map(function (v) { return [v]; }));
  });
  plan.blocks.forEach(function (b) {
    if (!b.values.length || !b.values[0].length) return;
    sheet.getRange(b.r, b.c, b.values.length, b.values[0].length).setValues(b.values);
  });

  // Ομαδοποίηση των patches ανά γραμμή σε συνεχόμενα τμήματα: getValues -> αλλαγές -> setValues
  var byRow = {};
  plan.patches.forEach(function (p) { (byRow[p.r] = byRow[p.r] || []).push(p); });
  Object.keys(byRow).forEach(function (rk) {
    var list = byRow[rk].sort(function (a, b) { return a.c - b.c; });
    var r = Number(rk);
    var c0 = list[0].c, c1 = list[list.length - 1].c;
    var rng = sheet.getRange(r, c0, 1, c1 - c0 + 1);
    var formulas = rng.getFormulas()[0];
    var vals = rng.getValues()[0];
    var out = vals.map(function (v, i) { return formulas[i] ? formulas[i] : v; });
    list.forEach(function (p) {
      // 2.15.0: σβήνει μόνο ό,τι έγραψε το πρόγραμμα ως εκτίμηση (≈…), όχι μια τιμή που γράφτηκε με το χέρι.
      if (p.ifEstimate) {
        var cur = out[p.c - c0];
        if (typeof cur === 'string' && cur.charAt(0) === '≈') out[p.c - c0] = '';
        return;
      }
      out[p.c - c0] = p.v;
    });
    rng.setValues([out]);
  });

  sheet.getRange(layout.inputs.updated.r, layout.inputs.updated.c)
    .setValue(swimTF_('Ενημέρωση {0} · έκδοση {1}', Utilities.formatDate(new Date(), Session.getScriptTimeZone(), 'dd/MM/yyyy HH:mm:ss'), SWIM_VERSION));
}

// ---------------------------------------------------------------------------------------------
// Elite αναφορές: χρόνοι σύγκρισης για το Δ στα περάσματα (στο spreadsheet των αναφορών)
//
// Μορφή: μία γραμμή ανά σημείο ελέγχου. Το όνομα (και τα στοιχεία του αγωνίσματος) γράφονται μόνο
// στην πρώτη γραμμή κάθε αναφοράς· οι επόμενες γραμμές με κενό όνομα ανήκουν στην ίδια αναφορά.
// Έτσι επικολλάς κατευθείαν τις στήλες Distance / Time από το Excel ανάλυσης.
// ---------------------------------------------------------------------------------------------

var SWIM_REFERENCES_SHEET = 'Elite αναφορές';
var SWIM_REF_HEADERS = ['Αναφορά', 'Φύλο', 'Στυλ', 'Απόσταση', 'Πισίνα', 'Πηγή / σημειώσεις', 'Σημείο (μ.)', 'Χρόνος (s)', 'Race ID', 'Χεριές τμήματος'];
var SWIM_REF = { name: 0, gender: 1, style: 2, distance: 3, pool: 4, source: 5, d: 6, t: 7, raceId: 8, strokes: 9 };
var SWIM_REF_NOTES = [
  'Όνομα της αναφοράς (π.χ. "WR 2024 – Pan Zhanle" ή "EJC 2025 Final – 1ος"). Γράφεται μόνο στην πρώτη γραμμή: ' +
    'οι επόμενες γραμμές με κενό όνομα είναι τα υπόλοιπα περάσματα της ίδιας αναφοράς.',
  'Ανδρών / Γυναικών (ή κενό). Αν ο αθλητής έχει φύλο, το Kinovea δείχνει μόνο τις αναφορές του ίδιου φύλου.',
  'fs, bk, br, fly, im (ή ελεύθερο, ύπτιο, πρόσθιο, πεταλούδα, μικτή).',
  'Απόσταση του αγωνίσματος: 50, 100, 200, 400, 800, 1500 ή 4x100, 4x200 για σκυταλοδρομίες.',
  '50 ή 25 (μέτρα πισίνας), 25y για πισίνα 25 γιαρδών. Κενό = 50.',
  'Ελεύθερο κείμενο (διοργάνωση, ημερομηνία, πηγή των χρόνων).',
  'Απόσταση του περάσματος σε μέτρα (ή γιάρδες σε πισίνα 25y): 15, 25, 35, 45, 50, 100… Δεν χρειάζονται όλα τα σημεία: το Δ βγαίνει όπου υπάρχει χρόνος.',
  'Χρόνος από το σήμα εκκίνησης: 26.12 ή 1:02.35.',
  'Συμπληρώνεται αυτόματα όταν η αναφορά προέρχεται από ανάλυση του Kinovea.',
  'Προαιρετικά: χεριές του τμήματος που τελειώνει σε αυτό το σημείο (όπως η στήλη Χεριές του Excel). Με αυτές το report συγκρίνει και συχνότητα, DPS και ΔΑΚ.'
];

function swimReferencesSheet_(ss) {
  var sh = ss.getSheetByName(SWIM_REFERENCES_SHEET);
  if (sh) {
    // Παλιότερη μορφή (χωρίς τη στήλη των χεριών): προσθήκη της κεφαλίδας.
    var width = sh.getLastColumn();
    if (width < SWIM_REF_HEADERS.length) {
      for (var c = Math.max(width, 1); c < SWIM_REF_HEADERS.length; c++) {
        sh.getRange(1, c + 1).setValue(SWIM_REF_HEADERS[c]).setFontWeight('bold').setBackground(SWIM_COLORS.header).setNote(SWIM_REF_NOTES[c]);
      }
    }
    return sh;
  }
  sh = ss.insertSheet(SWIM_REFERENCES_SHEET);
  var header = sh.getRange(1, 1, 1, SWIM_REF_HEADERS.length);
  header.setValues([SWIM_REF_HEADERS]).setFontWeight('bold').setBackground(SWIM_COLORS.header);
  for (var i = 0; i < SWIM_REF_HEADERS.length; i++) sh.getRange(1, i + 1).setNote(SWIM_REF_NOTES[i]);
  sh.setFrozenRows(1);
  // Κείμενο στη στήλη του χρόνου, ώστε το 1:02.35 να μένει όπως γράφεται.
  sh.getRange(2, SWIM_REF.t + 1, Math.max(1, sh.getMaxRows() - 1), 1).setNumberFormat('@');
  sh.getRange(2, SWIM_REF.distance + 1, Math.max(1, sh.getMaxRows() - 1), 1).setNumberFormat('@');
  [260, 90, 60, 80, 60, 260, 90, 90, 120, 90].forEach(function (w, i) { sh.setColumnWidth(i + 1, w); });
  return sh;
}

function swimStyleCode_(v) {
  var s = swimNormText_(v);
  if (!s) return null;
  var map = [
    ['IM', 'im'], ['MEDLEY', 'im'], ['ΜΙΚΤ', 'im'], ['ΑΤΟΜΙΚΗ ΜΙΚΤΗ', 'im'],
    ['FS', 'fs'], ['FREE', 'fs'], ['ΕΛΕΥΘ', 'fs'], ['ΕΛ', 'fs'],
    ['BK', 'bk'], ['BACK', 'bk'], ['ΥΠΤ', 'bk'], ['ΥΠ', 'bk'],
    ['BR', 'br'], ['BREAST', 'br'], ['ΠΡΟΣΘ', 'br'], ['ΠΡ', 'br'],
    ['FLY', 'fly'], ['BUTTER', 'fly'], ['ΠΕΤΑΛ', 'fly'], ['ΠΕΤ', 'fly']
  ];
  for (var i = 0; i < map.length; i++) {
    if (s === map[i][0] || s.indexOf(map[i][0]) === 0) return map[i][1];
  }
  return null;
}

/** "100" → {100, false}, "4x100" → {400, true}. */
function swimDistanceValue_(v) {
  var s = String(v === null || v === undefined ? '' : v).trim().toLowerCase().replace(/\s+/g, '');
  var m = s.match(/^(\d+)[x×χ*](\d+)/);
  if (m) return { distance: Number(m[1]) * Number(m[2]), relay: true };
  m = s.match(/^(\d+)/);
  return { distance: m ? Number(m[1]) : 0, relay: false };
}

function swimPoolValue_(v) {
  var s = swimNormText_(v);
  if (!s) return 50;
  if (s.indexOf('SC') === 0 || s.indexOf('25') === 0) return 25;
  return 50;
}

/** Φύλο: 'M' (Ανδρών), 'F' (Γυναικών) ή '' όταν δεν είναι γνωστό. */
function swimGenderCode_(v) {
  var g = swimNormText_(v);
  if (!g) return '';
  if (/^(ΓΥΝ|ΘΗΛ|ΚΟΡ|ΝΕΑΝ|ΠΑΓΚΟΡ|FEM|WOM|GIRL|LAD|F$|W$|Γ$|Θ$)/.test(g)) return 'F';
  if (/^(ΑΝΔ|ΑΡΡ|ΑΓΟΡ|ΕΦΗΒ|ΠΑΜΠ|ΠΑΙΔ|MAL|MEN|MAN|BOY|M$|Α$|A$)/.test(g)) return 'M';
  return '';
}

/** Χρόνος σε δευτερόλεπτα από τιμή κελιού: αριθμός, "26,12", "1:02.35", ή ημερομηνία/ώρα (μέσω του κειμένου του κελιού). */
function swimRefTime_(value, display) {
  if (typeof value === 'number') return value > 0 ? value : null;
  var s = String(value instanceof Date ? display : (value === null || value === undefined ? '' : value)).trim().replace(/,/g, '.');
  if (!s) return null;
  var parts = s.split(':');
  var total = 0;
  for (var i = 0; i < parts.length; i++) {
    var n = Number(parts[i]);
    if (!isFinite(n) || parts[i] === '') return null;
    total = total * 60 + n;
  }
  return total > 0 ? total : null;
}

function swimReferences_() {
  var sh = swimReferencesSheet_(swimReportsSpreadsheet_());
  var last = sh.getLastRow();
  var out = { references: [], skipped: [] };
  if (last < 2) return out;

  var width = SWIM_REF_HEADERS.length;
  var range = sh.getRange(2, 1, last - 1, width);
  var values = range.getValues();
  var display = range.getDisplayValues();
  var current = null, ids = {};

  for (var i = 0; i < values.length; i++) {
    var row = values[i], rowNumber = i + 2;
    var name = String(row[SWIM_REF.name] === null ? '' : row[SWIM_REF.name]).trim();
    if (name) {
      var style = swimStyleCode_(row[SWIM_REF.style]);
      var dist = swimDistanceValue_(row[SWIM_REF.distance]);
      current = null;
      if (!style) { out.skipped.push(swimTF_('γραμμή {0}: άγνωστο στυλ "{1}"', rowNumber, row[SWIM_REF.style])); continue; }
      if (!dist.distance) { out.skipped.push(swimTF_('γραμμή {0}: λείπει η απόσταση', rowNumber)); continue; }
      current = {
        id: '', name: name, gender: String(row[SWIM_REF.gender] || '').trim(), style: style,
        distance: dist.distance, relay: dist.relay, pool: swimPoolValue_(row[SWIM_REF.pool]), poolUnit: swimPoolUnit_(null, row[SWIM_REF.pool]),
        source: String(row[SWIM_REF.source] || '').trim(), raceId: String(row[SWIM_REF.raceId] || '').trim(), times: []
      };
      var poolKey = current.pool + (current.poolUnit === 'yd' ? 'y' : '');
      var id = current.raceId || ['sheet', name, style, (dist.relay ? '4x' + dist.distance / 4 : dist.distance), poolKey, current.gender].join('|');
      if (ids[id]) id += '#' + rowNumber;
      ids[id] = true;
      current.id = id;
      out.references.push(current);
    }
    if (!current) continue;

    var dRaw = row[SWIM_REF.d], tRaw = row[SWIM_REF.t];
    if ((dRaw === '' || dRaw === null) && (tRaw === '' || tRaw === null)) continue;
    var d = swimNum_(typeof dRaw === 'string' ? dRaw.replace(',', '.') : dRaw);
    var t = swimRefTime_(tRaw, display[i][SWIM_REF.t]);
    if (d === null || d <= 0) continue; // π.χ. η γραμμή 0 (χρόνος αντίδρασης) του Excel
    if (t === null) { out.skipped.push(swimTF_('γραμμή {0}: μη έγκυρος χρόνος "{1}"', rowNumber, display[i][SWIM_REF.t])); continue; }
    var nRaw = row[SWIM_REF.strokes];
    var n = swimNum_(typeof nRaw === 'string' ? nRaw.replace(',', '.') : nRaw);
    var p = { d: d, t: Math.round(t * 1000) / 1000 };
    if (n !== null && n >= 0) p.n = n;
    current.times.push(p);
  }

  out.references = out.references.filter(function (r) {
    var seen = {};
    r.times = r.times.filter(function (p) { if (seen[p.d]) return false; seen[p.d] = true; return true; })
      .sort(function (a, b) { return a.d - b.d; });
    return r.times.length > 0;
  });
  return out;
}

function swimDeleteReferenceBlock_(sh, raceId) {
  var last = sh.getLastRow();
  if (!raceId || last < 2) return 0;
  var values = sh.getRange(2, 1, last - 1, SWIM_REF_HEADERS.length).getValues();
  for (var i = 0; i < values.length; i++) {
    if (String(values[i][SWIM_REF.raceId]).trim() !== raceId) continue;
    var count = 1;
    while (i + count < values.length && !String(values[i + count][SWIM_REF.name]).trim()) count++;
    sh.deleteRows(i + 2, count);
    return count;
  }
  return 0;
}

function swimSaveReference_(raw) {
  var ref = raw || {};
  var name = String(ref.name || '').trim() || 'Αναφορά';
  var style = swimStyleCode_(ref.style);
  var distance = swimNum_(ref.distance) || 0;
  if (!style || !distance) throw new Error(swimT_('Η αναφορά χρειάζεται στυλ και απόσταση.'));
  var relay = !!ref.relay;
  var seen = {};
  var times = (ref.times || []).map(function (p) { return { d: swimNum_(p && p.d), t: swimNum_(p && p.t), n: swimNum_(p && p.n) }; })
    .filter(function (p) { if (p.d === null || p.d <= 0 || p.t === null || p.t <= 0 || seen[p.d]) return false; seen[p.d] = true; return true; })
    .sort(function (a, b) { return a.d - b.d; });
  if (!times.length) throw new Error(swimT_('Η αναφορά δεν έχει χρόνους.'));

  var raceId = String(ref.raceId || '').trim();
  var sh = swimReferencesSheet_(swimReportsSpreadsheet_());
  swimDeleteReferenceBlock_(sh, raceId);

  var distanceLabel = relay ? '4x' + distance / 4 : String(distance);
  var poolLabel = (swimNum_(ref.pool) || 50) + (swimPoolUnit_(ref.poolUnit, ref.pool) === 'yd' ? 'y' : '');
  var rows = times.map(function (p, i) {
    var t = String(Math.round(p.t * 100) / 100);
    var n = p.n === null || p.n === undefined ? '' : p.n;
    return i === 0
      ? [name, String(ref.gender || ''), style, distanceLabel, poolLabel, String(ref.source || ''), p.d, t, raceId, n]
      : ['', '', '', '', '', '', p.d, t, '', n];
  });
  var start = sh.getLastRow() + 1;
  var needed = start + rows.length - 1 - sh.getMaxRows();
  if (needed > 0) sh.insertRowsAfter(sh.getMaxRows(), needed);
  sh.getRange(start, SWIM_REF.distance + 1, rows.length, 1).setNumberFormat('@');
  sh.getRange(start, SWIM_REF.pool + 1, rows.length, 1).setNumberFormat('@');
  sh.getRange(start, SWIM_REF.t + 1, rows.length, 1).setNumberFormat('@');
  sh.getRange(start, 1, rows.length, SWIM_REF_HEADERS.length).setValues(rows);
  sh.getRange(start, 1, 1, SWIM_REF_HEADERS.length).setFontWeight('bold');
  return { ok: true, version: SWIM_VERSION, name: name, count: rows.length, row: start, sheet: SWIM_REFERENCES_SHEET };
}

function swimReferenceFromRace_(race, name) {
  var label = name || [race.athlete, [race.competition, race.round].filter(function (x) { return x; }).join(' ')]
    .filter(function (x) { return x; }).join(' – ') || 'Αναφορά';
  var analysis = swimAnalyze_(race);
  return {
    raceId: race.id, name: label, gender: race.gender, style: race.style, distance: race.distance, relay: race.relay, pool: race.pool,
    poolUnit: race.poolUnit,
    source: [race.competition, race.round, race.date].filter(function (x) { return x; }).join(' · '),
    times: analysis.rows.filter(function (r) { return r.t !== null && r.t > 0; })
      .map(function (r) { return r.strokes === null ? { d: r.d, t: r.t } : { d: r.d, t: r.t, n: r.strokes }; })
  };
}

function swimReferenceSelected() {
  var ui = SpreadsheetApp.getUi();
  var id = swimSelectedRaceId_();
  var stored = id ? swimStoredRace_(id) : null;
  if (!stored) { ui.alert('Επίλεξε μια γραμμή στο φύλλο "' + SWIM_SUMMARY_SHEET + '" (ή άνοιξε το φύλλο της ανάλυσης) και ξαναδοκίμασε.'); return; }
  var race = swimNormalizeRace_(stored.race);
  var ref = swimReferenceFromRace_(race);
  if (!ref.times.length) { ui.alert('Η ανάλυση δεν έχει χρόνους περασμάτων.'); return; }
  var res = swimSaveReference_(ref);
  ui.alert('Η ανάλυση μπήκε στο φύλλο "' + SWIM_REFERENCES_SHEET + '" ως "' + res.name + '" (' + res.count + ' περάσματα).\n' +
    'Στο Kinovea: καρτέλα Κολύμβηση → ↻ για να εμφανιστεί στη σύγκριση.');
}

function swimOpenReferences() {
  var ss = swimReportsSpreadsheet_();
  var sh = swimReferencesSheet_(ss);
  var url = ss.getUrl() + '#gid=' + sh.getSheetId();
  var html = '<div style="font-family:Arial;font-size:13px;line-height:1.5">' +
    '<p><a href="' + url + '" target="_blank">Άνοιγμα του φύλλου "' + SWIM_REFERENCES_SHEET + '"</a></p>' +
    '<p>Μία γραμμή ανά πέρασμα. Όνομα, φύλο, στυλ, απόσταση και πισίνα μόνο στην πρώτη γραμμή κάθε αναφοράς.' +
    ' Μπορείς να επικολλήσεις τις στήλες <b>Distance</b> και <b>Time</b> από το Excel ανάλυσης στις στήλες "Σημείο" και "Χρόνος".</p>' +
    '<p style="color:#666">Το Kinovea δείχνει το Δ σε κάθε πέρασμα όπου η αναφορά έχει χρόνο (π.χ. μόνο στα 50άρια, αν έχεις επίσημα περάσματα).</p></div>';
  SpreadsheetApp.getUi().showModalDialog(HtmlService.createHtmlOutput(html).setWidth(480).setHeight(220), 'Elite αναφορές');
}

// ---------------------------------------------------------------------------------------------
// Συγκρίσεις: PB (άλλη ανάλυση του αθλητή), elite αναφορά, τελικός (αναφορές της ίδιας πηγής), επίπεδα
// ---------------------------------------------------------------------------------------------

/** Αγώνας για ανάλυση από μια αναφορά (χρόνοι ανά σημείο και, αν υπάρχουν, χεριές ανά τμήμα). */
function swimReferenceRace_(ref) {
  var strokes = {}, any = false;
  var times = (ref.times || []).map(function (p) {
    var d = swimNum_(p && p.d), t = swimNum_(p && p.t), n = swimNum_(p && p.n);
    if (d !== null && n !== null) { strokes[d] = n; any = true; }
    return { d: d, t: t };
  }).filter(function (p) { return p.d !== null && p.d > 0 && p.t !== null && p.t > 0; });
  var race = swimNormalizeRace_({
    id: 'ref:' + String(ref.id || ref.name || ''), athlete: String(ref.name || 'Αναφορά'), gender: String(ref.gender || ''),
    style: ref.style, relay: !!ref.relay, distance: ref.distance, pool: ref.pool, poolUnit: ref.poolUnit,
    checkpoints: times, strokeRounding: 0
  });
  if (any) race.segmentStrokes = strokes;
  return race;
}

function swimSameEvent_(a, b) {
  return a && b && a.style === b.style && Number(a.distance) === Number(b.distance) && !!a.relay === !!b.relay &&
    Number(a.pool) === Number(b.pool) && (a.poolUnit || 'm') === (b.poolUnit || 'm');
}

/**
 * Σύντομη περιγραφή ενός αγώνα: "Final · EJC 2026 · 2.7.2026 · 2:00.38". shown: για το report, με τη φάση στη γλώσσα του
 * (χωρίς: όπως τη λίστα των αναλύσεων που κρατά το Kinovea).
 */
function swimRaceLabel_(race, analysis, shown) {
  var parts = [shown ? swimL_(race.round) : race.round, race.competition, race.date].filter(function (x) { return x; });
  var ft = analysis && analysis.summary.finalTime;
  if (ft) parts.push(swimFormatTime_(ft));
  return parts.join(' · ') || race.athlete || (shown ? swimT_('Αγώνας') : 'Αγώνας');
}

function swimFormatTime_(t) {
  if (t === null || t === undefined || !isFinite(t)) return '';
  if (t < 60) return (Math.round(t * 100) / 100).toFixed(2);
  var m = Math.floor(t / 60), s = t - m * 60;
  var ss = (Math.round(s * 100) / 100).toFixed(2);
  if (Number(ss) >= 60) { m++; ss = '0.00'; }
  return m + ':' + (Number(ss) < 10 ? '0' : '') + ss;
}

/**
 * Δεδομένα σύγκρισης του αγώνα (χρησιμοποιεί τα φύλλα: ευρετήριο, αναφορές, επίπεδα):
 * { pb: {id, label, race, analysis}, elite: {...}, finalists: [{label, race, analysis}], benchmarks: {...} }.
 * compare.pb: το Race ID μιας άλλης ανάλυσης, "auto" για τον καλύτερο χρόνο του αθλητή ή κενό.
 */
/**
 * (2.36.0) Ένας αγώνας σύγκρισης (ΑΡ, αναφορά, φιναλίστ) σε γιάρδες χωρίς mark15 (μια ανάλυση πριν από το Kinovea 2.49.0, μια αναφορά)
 * με το σημάδι των 15 μ. του αγώνα: οι αποστάσεις και οι ταχύτητες όπως του αγώνα. Ο ίδιος αγώνας.
 */
function swimSameMark_(other, race) {
  if (other && race && race.mark15 !== undefined && other.poolUnit === 'yd' && other.mark15 === undefined && Number(other.pool) === Number(race.pool))
    other.mark15 = race.mark15;
  return other;
}

/**
 * (2.38.0) Ποιος είναι η αναφορά, για το report (κάτω από τις συγκρίσεις των σελίδων και των διαφανειών): ο αθλητής, η διοργάνωση και η
 * ημερομηνία της ανάλυσης από την οποία έγινε (raceId: ανάλυση του ευρετηρίου, π.χ. άλλος κολυμβητής του ίδιου βίντεο ή άλλη ανάλυση του
 * Google Sheet), αλλιώς το όνομα και η πηγή της αναφοράς (φύλλο «Elite αναφορές»: π.χ. "WR 2024 – Pan Zhanle", "Paris 2024 · Final").
 */
function swimRefWho_(ref) {
  var s = function (v) { return String(v === null || v === undefined ? '' : v).trim(); };
  var out = { athlete: s(ref && ref.name), competition: s(ref && ref.source), date: '', fromRace: false };
  var id = s(ref && ref.raceId);
  if (!id) return out;
  try {
    var stored = swimStoredRace_(id);
    var r = stored && stored.race;
    if (r && (s(r.athlete) || s(r.competition) || s(r.location))) {
      if (s(r.athlete)) out.athlete = s(r.athlete);
      out.competition = s(r.competition) || s(r.location);
      out.date = s(r.date);
      out.fromRace = true;
    }
  } catch (e) { /* όπως στο φύλλο */ }
  return out;
}

function swimComparisons_(race) {
  var out = { pb: null, elite: null, finalists: [], benchmarks: null };
  var pbId = race.compare && race.compare.pb ? String(race.compare.pb) : '';
  if (pbId === 'auto') {
    try { pbId = swimAutoPb_(race); } catch (e) { pbId = ''; }
  }
  if (pbId && pbId !== race.id) {
    try {
      var stored = swimStoredRace_(pbId);
      if (stored) {
        var pr = swimSameMark_(swimNormalizeRace_(stored.race), race);
        if (swimSameEvent_(pr, race)) {
          var pa = swimAnalyze_(pr);
          // 2.34.0: στα αγγλικά η φάση του αγώνα στα αγγλικά (Final, Heats…), όπως στις σελίδες.
          out.pb = { id: pbId, label: 'PB: ' + swimRaceLabel_(pr, pa, SWIM_LANG_ === 'en'), race: pr, analysis: pa };
        }
      }
    } catch (e) { /* χωρίς PB */ }
  }

  if (race.reference && race.reference.times && race.reference.times.length) {
    var er = swimSameMark_(swimReferenceRace_(race.reference), race);
    if (swimSameEvent_(er, race)) {
      out.elite = { id: String(race.reference.id || ''), label: String(race.reference.name || 'Elite'), race: er, analysis: swimAnalyze_(er),
        who: swimRefWho_(race.reference) };
      // Ο τελικός: όλες οι αναφορές του ίδιου αγωνίσματος με την ίδια πηγή (π.χ. οι 8 φιναλίστ).
      var source = String(race.reference.source || '').trim();
      if (source) {
        try {
          swimReferences_().references.forEach(function (r) {
            if (String(r.source || '').trim() !== source || !swimSameEvent_(r, race)) return;
            if (swimGenderCode_(r.gender) && swimGenderCode_(race.gender) && swimGenderCode_(r.gender) !== swimGenderCode_(race.gender)) return;
            var fr = swimSameMark_(swimReferenceRace_(r), race);
            out.finalists.push({ label: r.name, race: fr, analysis: swimAnalyze_(fr) });
          });
        } catch (e) { out.finalists = []; }
        if (out.finalists.length < 2) out.finalists = [];
      }
    }
  }

  // Ο τελικός του αγωνίσματος από το Kinovea (π.χ. οι 8 του ολυμπιακού τελικού): προηγείται των αναφορών της ίδιας πηγής.
  if (race.finals && race.finals.swimmers && race.finals.swimmers.length >= 2) {
    var fromKinovea = [];
    race.finals.swimmers.forEach(function (s) {
      try {
        var fr = swimReferenceRace_({ id: 'final:' + (s.rank || '') + ':' + s.name, name: s.name, gender: race.gender, style: race.style,
          relay: race.relay, distance: race.distance, pool: race.pool, poolUnit: race.poolUnit, times: s.times });
        swimSameMark_(fr, race);
        if (!swimSameEvent_(fr, race)) return;
        fromKinovea.push({ label: (s.rank ? s.rank + '. ' : '') + s.name, race: fr, analysis: swimAnalyze_(fr) });
      } catch (e) { /* χωρίς αυτόν */ }
    });
    if (fromKinovea.length >= 2) {
      out.finalists = fromKinovea;
      out.finalsLabel = race.finals.label;
    }
  }

  try { out.benchmarks = swimBenchmarksFor_(race, swimBenchmarks_()); } catch (e) { out.benchmarks = null; }
  return out;
}

/** Οι χρόνοι μιας ανάλυσης στα σημεία ελέγχου (για τη σύγκριση στο βίντεο, 2.8.0): [{ d, t }]. */
function swimCheckpointTimes_(race) {
  return (race.checkpoints || []).filter(function (c) { return c && c.d > 0 && c.t !== null && c.t !== undefined && isFinite(c.t) && c.t > 0; })
    .map(function (c) { return { d: c.d, t: Math.round(c.t * 1000) / 1000 }; });
}

/**
 * Οι άλλες αναλύσεις του ίδιου αθλητή στο ίδιο αγώνισμα και την ίδια πισίνα (για το PB), ταξινομημένες από τον καλύτερο
 * χρόνο. Διαβάζει πρώτα τις στήλες χωρίς τα JSON και ανοίγει το JSON μόνο για όσες ταιριάζουν. Από την 2.8.0 και με τους
 * χρόνους κάθε ανάλυσης (times), για σύγκριση στο βίντεο.
 */
function swimAnalysesFor_(query) {
  var q = query || {};
  var index = swimIndexSheet_(swimReportsSpreadsheet_());
  var last = index.getLastRow();
  var out = [];
  if (last < 2) return out;
  var want = swimNormalizeRace_({ style: q.style, distance: q.distance, relay: q.relay, pool: q.pool, poolUnit: q.poolUnit, checkpoints: [] });
  var athleteId = String(q.athleteId === undefined || q.athleteId === null ? '' : q.athleteId).trim();
  var athlete = swimNormText_(q.athlete);
  if (!athleteId && !athlete) return out;
  var eventLabel = swimIndexEventLabel_(want);
  var data = index.getRange(2, 1, last - 1, SWIM_IDX.sheetId).getValues();
  data.forEach(function (row, i) {
    var id = String(row[SWIM_IDX.id]);
    if (!id || id === String(q.raceId || '')) return;
    if (athleteId ? String(row[3]).trim() !== athleteId : swimNormText_(row[2]) !== athlete) return;
    if (String(row[4]) !== eventLabel || swimDistanceValue_(row[5]).distance !== want.distance) return;
    var r;
    try { r = swimNormalizeRace_(JSON.parse(swimIndexText_(index.getRange(i + 2, SWIM_IDX.json + 1).getValue()))); } catch (e) { return; }
    if (r.kind === 'training' || r.dq || !swimSameEvent_(r, want)) return;
    var ft = swimNum_(row[9]);
    var item = { id: id, label: swimRaceLabel_(r, { summary: { finalTime: ft } }), finalTime: ft, date: r.date, round: r.round, competition: r.competition,
      times: swimCheckpointTimes_(r) };
    // 2.30.0: και ο μέσος ΔΑΚ της (όπως στο PDF όταν είναι το PB): το σημάδι «ΑΡ» του στροφόμετρου του βίντεο.
    if (SWIM_DAK_ZONES) {
      try { item.dak = swimDak2_(swimAnalyze_(r).summary.avgDak); } catch (e) { item.dak = null; }
    }
    out.push(item);
  });
  out.sort(function (a, b) { return (a.finalTime || 1e9) - (b.finalTime || 1e9); });
  return out;
}

/** Πόσες αναλύσεις άλλων αθλητών επιστρέφονται για σύγκριση (οι καλύτεροι χρόνοι). */
var SWIM_EVENT_ANALYSES = 40;

/**
 * Πόσες αναλύσεις του αγωνίσματος κρατιούνται στην προσωρινή μνήμη (πριν βγουν του ίδιου αθλητή), για πόσο (s), και πόσα JSON
 * διαβάζονται το πολύ για να βρεθούν (το ευρετήριο δεν έχει φύλο ούτε πισίνα: τα άλλα ανοίγουν και αφήνονται).
 */
var SWIM_EVENT_CACHE = 60, SWIM_EVENT_CACHE_TIME = 3600, SWIM_EVENT_READS = 120;

/** Η στιγμή της τελευταίας αποθήκευσης ανάλυσης στο ευρετήριο (αλλάζει το κλειδί της προσωρινής μνήμης). */
function swimIndexStamp_() {
  try { return PropertiesService.getScriptProperties().getProperty('swimIndexStamp') || '0'; } catch (e) { return '0'; }
}

function swimTouchIndexStamp_() {
  try { PropertiesService.getScriptProperties().setProperty('swimIndexStamp', String(Date.now())); } catch (e) { /* χωρίς σήμανση */ }
}

/**
 * Αναλύσεις άλλων αθλητών στο ίδιο αγώνισμα, πισίνα και φύλο (όταν είναι γνωστό), για σύγκριση στο βίντεο (2.8.0): οι
 * καλύτεροι χρόνοι, με τους χρόνους στα σημεία ελέγχου. Διαβάζονται μόνο τα JSON των καλύτερων και μένουν στην προσωρινή
 * μνήμη του script για μία ώρα (μέχρι να μπει νέα ανάλυση): το Kinovea τις ζητά σε κάθε φόρτωση αγώνα.
 */
function swimEventAnalyses_(query) {
  var q = query || {};
  var index = swimIndexSheet_(swimReportsSpreadsheet_());
  var last = index.getLastRow();
  if (last < 2) return [];
  var want = swimNormalizeRace_({ style: q.style, distance: q.distance, relay: q.relay, pool: q.pool, poolUnit: q.poolUnit, checkpoints: [] });
  var athleteId = String(q.athleteId === undefined || q.athleteId === null ? '' : q.athleteId).trim();
  var athlete = swimNormText_(q.athlete);
  var gender = swimGenderCode_(q.gender);
  var eventLabel = swimIndexEventLabel_(want);
  // Το κλειδί: το αγώνισμα με την πισίνα του, το φύλο, το πλήθος των αναλύσεων και η τελευταία αποθήκευση ανάλυσης.
  var key = ['swimEvent', SWIM_VERSION, SWIM_LANG_, eventLabel, want.distance, want.pool, want.poolUnit || 'm', gender || '-', last,
    swimIndexStamp_()].join('|');
  var cache = null;
  try { cache = CacheService.getScriptCache(); } catch (e) { cache = null; }
  var list = cache ? swimCacheGet_(cache, key) : null;
  if (!Array.isArray(list)) {
    list = swimEventCandidates_(index, last, want, gender, eventLabel);
    if (cache) swimCachePut_(cache, key, list, SWIM_EVENT_CACHE_TIME);
  }
  var out = [];
  for (var k = 0; k < list.length && out.length < SWIM_EVENT_ANALYSES; k++) {
    var c = list[k];
    if (c.id === String(q.raceId || '')) continue;
    // Όχι ο ίδιος αθλητής (αυτές οι αναλύσεις είναι στη λίστα του PB).
    if ((athleteId && c.athleteId === athleteId) || (athlete && c.athleteKey === athlete)) continue;
    out.push({ id: c.id, athlete: c.athlete, gender: c.gender, label: c.label, finalTime: c.finalTime, date: c.date, round: c.round,
      competition: c.competition, times: c.times });
  }
  return out;
}

/** Μέγεθος ενός κομματιού της προσωρινής μνήμης (χαρακτήρες: ως 2 bytes ο καθένας, κάτω από τα 100 KB μιας τιμής). */
var SWIM_CACHE_PART = 45000;

/**
 * Μια τιμή της προσωρινής μνήμης σε κομμάτια (ένας αγώνας 1500μ. έχει 150 χρόνους: 60 αναλύσεις δεν χωρούν σε μία τιμή):
 * στο κλειδί το πλήθος των κομματιών, στα κλειδιά «κλειδί|i» τα κομμάτια. Αν κάτι λείπει, null (ξαναδιαβάζεται).
 */
function swimCacheGet_(cache, key) {
  try {
    var n = Number(cache.get(key));
    if (!(n >= 1 && n <= 40)) return null;
    var keys = [];
    for (var i = 0; i < n; i++) keys.push(key + '|' + i);
    var parts = cache.getAll(keys), text = '';
    for (var j = 0; j < n; j++) {
      if (typeof parts[keys[j]] !== 'string') return null;
      text += parts[keys[j]];
    }
    return JSON.parse(text);
  } catch (e) {
    return null;
  }
}

function swimCachePut_(cache, key, value, seconds) {
  try {
    var text = JSON.stringify(value), n = Math.max(1, Math.ceil(text.length / SWIM_CACHE_PART)), parts = {};
    if (n > 40) return;
    for (var i = 0; i < n; i++) parts[key + '|' + i] = text.substring(i * SWIM_CACHE_PART, (i + 1) * SWIM_CACHE_PART);
    cache.putAll(parts, seconds);
    cache.put(key, String(n), seconds);
  } catch (e) { /* χωρίς προσωρινή μνήμη: διαβάζεται ξανά την επόμενη φορά */ }
}

/** Οι καλύτερες αναλύσεις του αγωνίσματος (ως SWIM_EVENT_CACHE) με τους χρόνους τους: το JSON μόνο τους διαβάζεται. */
function swimEventCandidates_(index, last, want, gender, eventLabel) {
  var data = index.getRange(2, 1, last - 1, SWIM_IDX.sheetId).getValues();
  var match = [];
  data.forEach(function (row, i) {
    var id = String(row[SWIM_IDX.id]);
    if (!id) return;
    if (String(row[4]) !== eventLabel || swimDistanceValue_(row[5]).distance !== want.distance) return;
    var ft = swimNum_(row[9]);
    if (!(ft > 0)) return;
    match.push({ i: i, id: id, ft: ft, athleteId: String(row[3]).trim(), athleteKey: swimNormText_(row[2]) });
  });
  match.sort(function (a, b) { return a.ft - b.ft; });
  var out = [];
  for (var k = 0; k < match.length && k < SWIM_EVENT_READS && out.length < SWIM_EVENT_CACHE; k++) {
    var m = match[k], r;
    try { r = swimNormalizeRace_(JSON.parse(swimIndexText_(index.getRange(m.i + 2, SWIM_IDX.json + 1).getValue()))); } catch (e) { continue; }
    if (r.kind === 'training' || r.dq || !swimSameEvent_(r, want)) continue;
    if (gender && swimGenderCode_(r.gender) && swimGenderCode_(r.gender) !== gender) continue;
    var times = swimCheckpointTimes_(r);
    if (!times.length) continue;
    out.push({ id: m.id, athleteId: m.athleteId, athleteKey: m.athleteKey, athlete: r.athlete, gender: r.gender,
      label: swimRaceLabel_(r, { summary: { finalTime: m.ft } }), finalTime: m.ft, date: r.date, round: r.round, competition: r.competition,
      times: times });
  }
  return out;
}

/** Ημερομηνία "2.7.2026", "02/07/2026" ή "2026-07-02" → 20260702 (για σύγκριση), αλλιώς null. */
function swimDateKey_(s) {
  var t = String(s === null || s === undefined ? '' : s).trim();
  var m = t.match(/^(\d{4})-(\d{1,2})-(\d{1,2})/);
  if (m) return Number(m[1]) * 10000 + Number(m[2]) * 100 + Number(m[3]);
  m = t.match(/^(\d{1,2})[.\/-](\d{1,2})[.\/-](\d{2,4})/);
  if (!m) return null;
  var y = Number(m[3]);
  if (y < 100) y += 2000;
  return y * 10000 + Number(m[2]) * 100 + Number(m[1]);
}

/**
 * (2.28.0) Το ατομικό ρεκόρ κάθε κολυμβητή ενός ομαδικού στο αγώνισμα του σκέλους του (ίδιο στυλ, η απόσταση του σκέλους, ίδια πισίνα·
 * όχι σκέλος σκυταλοδρομίας ή προπόνηση), από τις αναλύσεις του, όχι μεταγενέστερο από τον αγώνα: [{ leg, id, label, race, analysis }
 * ή null] για τα σκέλη 1–4.
 */
function swimRelayPbs_(race) {
  var out = [null, null, null, null];
  if (!swimIsRelayOfFour_(race) || !race.relayLegs || !race.relayLegs.length) return out;
  var L = race.distance / 4, day = swimDateKey_(race.date);
  race.relayLegs.forEach(function (l) {
    if (!l.athleteId) return;
    var style = ['fs', 'bk', 'br', 'fly'].indexOf(l.style) >= 0 ? l.style : swimStyleAt_(race, l.leg * L);
    try {
      var list = swimAnalysesFor_({ athleteId: l.athleteId, style: style, distance: L, relay: false, pool: race.pool, poolUnit: race.poolUnit,
        raceId: race.id });
      for (var i = 0; i < list.length; i++) {
        if (!list[i].finalTime) continue;
        var d = swimDateKey_(list[i].date);
        if (day !== null && d !== null && d > day) continue;
        var stored = swimStoredRace_(list[i].id);
        if (!stored) continue;
        var pr = swimNormalizeRace_(stored.race);
        if (pr.relay || pr.relayLeg || pr.kind === 'training') continue;
        out[l.leg - 1] = { leg: l.leg, id: list[i].id, label: list[i].label, race: pr, analysis: swimAnalyze_(pr) };
        break;
      }
    } catch (e) { /* χωρίς ατομικό ρεκόρ για αυτόν */ }
  });
  return out;
}

/** PB αυτόματα: ο καλύτερος χρόνος του αθλητή στο ίδιο αγώνισμα, όχι μεταγενέστερος από τον αγώνα. */
function swimAutoPb_(race) {
  var list = swimAnalysesFor_({ athleteId: race.athleteId, athlete: race.athlete, style: race.style, distance: race.distance,
    relay: race.relay, pool: race.pool, poolUnit: race.poolUnit, raceId: race.id });
  var day = swimDateKey_(race.date);
  for (var i = 0; i < list.length; i++) {
    if (!list[i].finalTime) continue;
    var d = swimDateKey_(list[i].date);
    if (day !== null && d !== null && d > day) continue;
    return list[i].id;
  }
  return '';
}

// ---------------------------------------------------------------------------------------------
// Επίπεδα (πίνακες 2015–2024 του Excel): εκκίνηση 0-15μ., στροφή τοίχος → 15μ. (κεφάλι), στροφές μικτής
// ---------------------------------------------------------------------------------------------

var SWIM_BENCH_SHEET = 'Επίπεδα';
var SWIM_BENCH_LEVELS = ['Καλύτερη Επίδοση', 'Ολυμπ./Παγκόσμιο 1ος', 'Top 3', 'Top 8', 'Top 16', 'Junior μετάλλιο'];
var SWIM_BENCH_HEADERS = ['Δείκτης', 'Φύλο', 'Στυλ', 'Απόσταση', 'Πισίνα', 'Στροφή'].concat(SWIM_BENCH_LEVELS).concat(['Πηγή']);

function swimBenchmarksSheet_(ss) {
  var sh = ss.getSheetByName(SWIM_BENCH_SHEET);
  if (sh) return sh;
  sh = ss.insertSheet(SWIM_BENCH_SHEET);
  sh.getRange(1, 1, 1, SWIM_BENCH_HEADERS.length).setValues([SWIM_BENCH_HEADERS]).setFontWeight('bold').setBackground(SWIM_COLORS.header);
  sh.getRange(1, 1).setNote('"Εκκίνηση 0-15μ." (σήμα → κεφάλι στα 15μ.), "Στροφή τοίχος-15μ." (επαφή → κεφάλι στα +15μ.) ή, για τη μικτή, "Στροφή" με το είδος στη στήλη Στροφή.');
  sh.getRange(1, 6).setNote('Μόνο για τη μικτή: π.χ. "Πεταλούδα → Ύπτιο" ή "Fly → Back".');
  sh.setFrozenRows(1);
  [150, 80, 70, 80, 60, 150, 110, 140, 70, 70, 70, 110, 150].forEach(function (w, i) { sh.setColumnWidth(i + 1, w); });
  return sh;
}

/** Όλες οι γραμμές του φύλλου "Επίπεδα". */
function swimBenchmarks_() {
  var ss = swimReportsSpreadsheet_();
  var sh = swimBenchmarksSheet_(ss);
  var last = sh.getLastRow();
  if (last < 2) return [];
  var values = sh.getRange(2, 1, last - 1, SWIM_BENCH_HEADERS.length).getValues();
  return swimParseBenchmarks_(values);
}

/** Γραμμές → [{kind: 'start'|'turn'|'im', gender, style, distance, pool, poolUnit, from, to, label, values: [6]}]. */
function swimParseBenchmarks_(values) {
  var out = [];
  values.forEach(function (row) {
    var kindText = swimNormText_(row[0]);
    if (!kindText) return;
    var dist = swimDistanceValue_(row[3]);
    var turnText = String(row[5] || '').trim();
    var kind = turnText ? 'im' : (kindText.indexOf('ΕΚΚΙΝ') >= 0 || kindText.indexOf('START') >= 0 ? 'start' : 'turn');
    var levels = [];
    for (var i = 0; i < SWIM_BENCH_LEVELS.length; i++) {
      var v = row[6 + i];
      levels.push(typeof v === 'number' ? v : swimNum_(String(v === null || v === undefined ? '' : v).replace(',', '.')));
    }
    if (!levels.some(function (v) { return v !== null; })) return;
    var b = {
      kind: kind, gender: swimGenderCode_(row[1]), style: swimStyleCode_(row[2]), distance: dist.distance, relay: dist.relay,
      pool: swimPoolValue_(row[4]), poolUnit: swimPoolUnit_(null, row[4]), values: levels, source: String(row[12] || '').trim(), label: turnText
    };
    if (kind === 'im') {
      var parts = turnText.split(/→|->|-/);
      b.from = parts.length > 1 ? swimStyleCode_(parts[0]) : null;
      b.to = parts.length > 1 ? swimStyleCode_(parts[parts.length - 1]) : null;
    }
    if (b.style) out.push(b);
  });
  return out;
}

/** Τα επίπεδα του αγωνίσματος του αγώνα: { start, turn, im: [...] } ή null. */
function swimBenchmarksFor_(race, list) {
  // 2.15.0: τα επίπεδα είναι των ατομικών αγωνισμάτων: μια σκυταλοδρομία (με τις αλλαγές στον μέσο όρο των στροφών) δεν συγκρίνεται.
  if (!list || !list.length || race.relay) return null;
  var g = swimGenderCode_(race.gender);
  var match = function (b) {
    return b.style === race.style && b.distance === race.distance && b.pool === race.pool && b.poolUnit === race.poolUnit &&
      (!g || !b.gender || b.gender === g);
  };
  var pick = function (kind) {
    var cand = list.filter(function (b) { return b.kind === kind && match(b); });
    cand.sort(function (a, b) { return (b.gender === g ? 1 : 0) - (a.gender === g ? 1 : 0); });
    return cand.length ? cand[0] : null;
  };
  var res = { levels: SWIM_BENCH_LEVELS, start: pick('start'), turn: pick('turn'), im: list.filter(function (b) { return b.kind === 'im' && match(b); }) };
  return res.start || res.turn || res.im.length ? res : null;
}

// ---------------------------------------------------------------------------------------------
// (2.30.0) Ζώνες ΔΑΚ: ELITE / ΥΨΗΛΟ / ΜΕΤΡΙΟ / ΧΑΜΗΛΟ από τον μέσο ΔΑΚ των αναλύσεών μας, ανά φύλο, στυλ, απόσταση και πισίνα
//
// Το φύλλο «Ζώνες ΔΑΚ» (στο αρχείο των αναφορών) έχει μία γραμμή ανά αγώνισμα: πόσες αναλύσεις μετρούν, τα όρια (ELITE ως το καλύτερο
// 10%, ΥΨΗΛΟ ως το 25%, ΜΕΤΡΙΟ ως το 75%· πάνω από αυτό ΧΑΜΗΛΟ), την κλίμακα του καντράν και, στην κρυφή στήλη «Τιμές», τον μέσο ΔΑΚ
// κάθε ανάλυσης (Race ID → τιμή). Κάθε αποθήκευση ανάλυσης ενημερώνει τη γραμμή της (swimDakNote_)· το μενού «Ζώνες ΔΑΚ» τις
// ξαναβγάζει όλες από το ευρετήριο (swimDakRebuild_). Με «Χειροκίνητα» τα όρια μιας γραμμής μένουν όπως τα έγραψε ο χρήστης.
// Το Kinovea τις παίρνει με τις αναλύσεις του αγωνίσματος, τις κρατά στον αγώνα και τις στέλνει πίσω (race.dakZones): το βίντεο και
// το PDF δείχνουν τις ίδιες. Η σύγκριση γίνεται στα δύο δεκαδικά, όπως φαίνεται ο ΔΑΚ.
// ---------------------------------------------------------------------------------------------

var SWIM_DAK_SHEET = 'Ζώνες ΔΑΚ';
var SWIM_DAK_HEADERS = ['Φύλο', 'Στυλ', 'Απόσταση', 'Πισίνα', 'Αναλύσεις', 'ELITE ως', 'ΥΨΗΛΟ ως', 'ΜΕΤΡΙΟ ως', 'Κλίμακα από', 'Κλίμακα ως',
  'Χειροκίνητα', 'Ενημέρωση', 'Τιμές'];
var SWIM_DAK_COL = { n: 4, elite: 5, high: 6, avg: 7, min: 8, max: 9, manual: 10, updated: 11, values: 12 };

/** Από πόσες αναλύσεις βγαίνουν ζώνες, και τα ποσοστά των ορίων: ELITE ως το καλύτερο 10%, ΥΨΗΛΟ ως το 25%, ΜΕΤΡΙΟ ως το 75%. */
var SWIM_DAK_MIN = 10;
var SWIM_DAK_SHARES = { elite: 0.10, high: 0.25, avg: 0.75 };
var SWIM_DAK_GENDERS = { M: 'Ανδρών', F: 'Γυναικών' };
var SWIM_DAK_NAMES = ['ELITE', 'ΥΨΗΛΟ', 'ΜΕΤΡΙΟ', 'ΧΑΜΗΛΟ'];

/**
 * (2.31.0) Ο ΔΑΚ που μετρά στις ζώνες: από 5 ως 40. Το 5 θέλει 35 μ. κάτω από 17.5 χεριές + δευτερόλεπτα (πιο γρήγορα από το παγκόσμιο
 * ρεκόρ, σχεδόν χωρίς χεριές), το 40 πάνω από 140 (σχεδόν ακίνητος): ό,τι είναι έξω είναι λάθος της ανάλυσης (σημεία με λάθος χρόνο, τμήματα
 * χωρίς χεριές), όχι ένας πιο αργός ή πιο γρήγορος κολυμβητής. Μένει στις τιμές της γραμμής, αλλά δεν μετρά.
 */
var SWIM_DAK_VALID = { min: 5, max: 40 };

function swimDakValid_(v) {
  return typeof v === 'number' && v >= SWIM_DAK_VALID.min && v <= SWIM_DAK_VALID.max;
}

/**
 * Το αγώνισμα ενός αγώνα για τις ζώνες ({ key, gender, style, distance, pool, poolUnit }), null όταν δεν μετρά: προπόνηση, DQ, ομαδικό,
 * σκέλος ομαδικού, χεριές ανά 50 του παλιού Excel (ο ΔΑΚ τους είναι όλου του 50, με τη στροφή), χωρίς φύλο.
 */
function swimDakEvent_(race) {
  if (!race || race.kind === 'training' || race.dq || race.relay || race.relayLeg || race.strokesPer50) return null;
  var g = swimGenderCode_(race.gender);
  var style = swimStyleCode_(race.style) || (['fs', 'bk', 'br', 'fly', 'im'].indexOf(race.style) >= 0 ? race.style : null);
  var distance = swimNum_(race.distance), pool = swimNum_(race.pool) || 50;
  if (!g || !style || !(distance > 0)) return null;
  var unit = race.poolUnit === 'yd' ? 'yd' : 'm';
  return { key: [g, style, distance, pool, unit].join('|'), gender: g, style: style, distance: distance, pool: pool, poolUnit: unit };
}

/** Μια τιμή του ΔΑΚ στα δύο δεκαδικά (όπως φαίνεται), null αν δεν είναι τιμή. */
function swimDak2_(v) {
  var n = swimNum_(v);
  return n !== null && n > 0 && n < 100 ? Math.round(n * 100 + 1e-9) / 100 : null;
}

/**
 * Τα όρια από τις τιμές (με γραμμική παρεμβολή, όπως το PERCENTILE του φύλλου), στα δύο δεκαδικά, και η κλίμακα του καντράν
 * (ανά 0.5, 0.6 του εύρους ELITE–ΜΕΤΡΙΟ πέρα από τα δύο άκρα): { n, elite, high, avg, min, max }· με λιγότερες από SWIM_DAK_MIN τιμές
 * μόνο { n }. (2.31.0) Μετρούν μόνο οι τιμές από 5 ως 40 (swimDakValid_), και το n είναι αυτές.
 */
function swimDakZonesOf_(values) {
  var v = (values || []).map(swimDak2_).filter(function (x) { return swimDakValid_(x); }).sort(function (a, b) { return a - b; });
  var n = v.length;
  if (n < SWIM_DAK_MIN) return { n: n };
  var at = function (p) {
    var r = p * (n - 1), i = Math.floor(r + 1e-9), f = r - i;
    return i + 1 < n ? v[i] + (v[i + 1] - v[i]) * f : v[i];
  };
  var e = swimDak2_(at(SWIM_DAK_SHARES.elite)), h = swimDak2_(at(SWIM_DAK_SHARES.high)), a = swimDak2_(at(SWIM_DAK_SHARES.avg));
  return swimDakScale_({ n: n, elite: e, high: h, avg: a });
}

/** Η κλίμακα του καντράν για τα όρια (όταν δεν τη δίνει ο χρήστης): ανά 0.5, τουλάχιστον 2 μονάδες. */
function swimDakScale_(z) {
  var span = Math.max(0.6, z.avg - z.elite);
  var lo = Math.floor((z.elite - 0.6 * span) * 2 + 1e-9) / 2, hi = Math.ceil((z.avg + 0.6 * span) * 2 - 1e-9) / 2;
  if (hi - lo < 2) { lo = Math.floor(((lo + hi) / 2 - 1) * 2) / 2; hi = lo + 2; }
  z.min = typeof z.min === 'number' && z.min < z.elite ? z.min : Math.max(0, lo);
  z.max = typeof z.max === 'number' && z.max > z.avg ? z.max : hi;
  return z;
}

/**
 * Οι ζώνες όπως έρχονται από το Kinovea (race.dakZones) ή από το φύλλο: { n, elite, high, avg, min, max, manual } με ELITE ≤ ΥΨΗΛΟ ≤
 * ΜΕΤΡΙΟ, αλλιώς null.
 */
function swimDakZonesNorm_(z) {
  if (!z || typeof z !== 'object') return null;
  var e = swimDak2_(z.elite), h = swimDak2_(z.high), a = swimDak2_(z.avg);
  if (e === null || h === null || a === null || e > h || h > a) return null;
  var out = { n: Math.max(0, Math.round(swimNum_(z.n) || 0)), elite: e, high: h, avg: a, manual: !!z.manual };
  var lo = swimNum_(z.min), hi = swimNum_(z.max);
  if (lo !== null) out.min = lo;
  if (hi !== null) out.max = hi;
  return swimDakScale_(out);
}

/** Η ζώνη μιας τιμής (0 ELITE, 1 ΥΨΗΛΟ, 2 ΜΕΤΡΙΟ, 3 ΧΑΜΗΛΟ) στα δύο δεκαδικά, όπως φαίνεται· null χωρίς ζώνες ή τιμή. */
function swimDakZoneOf_(zones, value) {
  var z = swimDakZonesNorm_(zones), v = swimDak2_(value);
  if (!z || v === null) return null;
  return v <= z.elite ? 0 : (v <= z.high ? 1 : (v <= z.avg ? 2 : 3));
}

function swimDakSheet_(ss) {
  var sh = ss.getSheetByName(SWIM_DAK_SHEET);
  if (sh) return sh;
  sh = ss.insertSheet(SWIM_DAK_SHEET);
  sh.getRange(1, 1, 1, SWIM_DAK_HEADERS.length).setValues([SWIM_DAK_HEADERS]).setFontWeight('bold').setBackground(SWIM_COLORS.header);
  swimDakHeaderNotes_(sh);
  sh.setFrozenRows(1);
  [80, 90, 80, 70, 85, 80, 80, 85, 90, 90, 95, 125, 120].forEach(function (w, i) { sh.setColumnWidth(i + 1, w); });
  sh.hideColumns(SWIM_DAK_COL.values + 1);
  return sh;
}

/** Οι σημειώσεις των επικεφαλίδων (στο νέο φύλλο, και ξανά από το μενού: 2.31.0 τι δεν μετρά). */
function swimDakHeaderNotes_(sh) {
  sh.getRange(1, 5).setNote('Πόσες αναλύσεις αγώνων με χεριές μετρούν (όχι προπονήσεις, DQ, ομαδικά, ούτε οι αγώνες του παλιού Excel με χεριές ανά 50, ' +
    'ούτε ΔΑΚ έξω από ' + SWIM_DAK_VALID.min + '–' + SWIM_DAK_VALID.max + ': λάθος της ανάλυσης, γραμμένες στη σημείωση του κελιού). Ζώνες βγαίνουν από ' +
    SWIM_DAK_MIN + ' και πάνω.');
  sh.getRange(1, 6).setNote('Ο μέσος ΔΑΚ ως το καλύτερο 10% των αναλύσεων (μικρότερος ΔΑΚ = καλύτερα).');
  sh.getRange(1, 7).setNote('Ως το καλύτερο 25%.');
  sh.getRange(1, 8).setNote('Ως το 75%. Πάνω από αυτό: ΧΑΜΗΛΟ.');
  sh.getRange(1, 11).setNote('Τσεκαρισμένο: τα όρια και η κλίμακα της γραμμής μένουν όπως τα έγραψες (δεν ξαναβγαίνουν από τις αναλύσεις).');
}

/**
 * (2.31.0) Η σημείωση του κελιού «Αναλύσεις» μιας γραμμής: οι αναλύσεις με ΔΑΚ έξω από 5–40, που δεν μετρούν (η τιμή και το Race ID τους,
 * για να βρεθούν στο φύλλο «Αγώνες»)· κενή όταν δεν υπάρχουν.
 */
function swimDakOutNote_(row) {
  var out = Object.keys(row.values).map(function (id) { return { id: id, v: swimDak2_(row.values[id]) }; })
    .filter(function (x) { return !swimDakValid_(x.v); })
    .sort(function (a, b) { return (a.v === null ? -1 : a.v) - (b.v === null ? -1 : b.v) || (a.id < b.id ? -1 : (a.id > b.id ? 1 : 0)); });
  if (!out.length) return '';
  return (out.length === 1 ? 'Δεν μετρά 1 ανάλυση' : 'Δεν μετρούν ' + out.length + ' αναλύσεις') + ' με ΔΑΚ έξω από ' + SWIM_DAK_VALID.min + '–' +
    SWIM_DAK_VALID.max + ' (λάθος της ανάλυσης: σημεία με λάθος χρόνο ή τμήματα χωρίς χεριές):\n' +
    out.map(function (x) { return (x.v === null ? '—' : x.v.toFixed(2)) + ' · Race ID ' + x.id; }).join('\n');
}

/** Οι γραμμές του φύλλου: [{ row, key, gender, style, distance, pool, poolUnit, values: { raceId: ΔΑΚ }, manual, typed }]. */
function swimDakRows_(sh) {
  var last = sh.getLastRow();
  if (last < 2) return [];
  var data = sh.getRange(2, 1, last - 1, SWIM_DAK_HEADERS.length).getValues();
  var out = [];
  data.forEach(function (r, i) {
    var g = swimGenderCode_(r[0]), style = swimStyleCode_(r[1]), distance = swimNum_(r[2]);
    if (!g || !style || !(distance > 0)) return;
    var pool = swimPoolValue_(r[3]), unit = swimPoolUnit_(null, r[3]);
    var values = {};
    try {
      var parsed = JSON.parse(String(r[SWIM_DAK_COL.values] || '{}'));
      if (parsed && typeof parsed === 'object') values = parsed;
    } catch (e) { values = {}; }
    var m = r[SWIM_DAK_COL.manual];
    out.push({ row: i + 2, key: [g, style, distance, pool, unit].join('|'), gender: g, style: style, distance: distance, pool: pool, poolUnit: unit,
      values: values, manual: m === true || /^(TRUE|ΝΑΙ|YES|X|✓)$/.test(swimNormText_(m)),
      typed: { elite: r[SWIM_DAK_COL.elite], high: r[SWIM_DAK_COL.high], avg: r[SWIM_DAK_COL.avg], min: r[SWIM_DAK_COL.min], max: r[SWIM_DAK_COL.max] } });
  });
  return out;
}

/** Οι ζώνες μιας γραμμής: όπως τις έγραψε ο χρήστης (Χειροκίνητα, όταν είναι σωστές), αλλιώς από τις τιμές της. */
function swimDakRowZones_(row) {
  var ids = Object.keys(row.values);
  var z = swimDakZonesOf_(ids.map(function (id) { return row.values[id]; }));
  if (row.manual) {
    var typed = swimDakZonesNorm_({ n: z.n, elite: row.typed.elite, high: row.typed.high, avg: row.typed.avg, min: row.typed.min, max: row.typed.max, manual: true });
    if (typed) return typed;
  }
  return z;
}

/** Γράφει μια γραμμή του φύλλου (στη θέση της, ή στο τέλος όταν είναι νέα). */
function swimDakWriteRow_(sh, row, stamp) {
  var z = swimDakRowZones_(row);
  var at = row.row || Math.max(1, sh.getLastRow()) + 1;
  row.row = at;
  var num = function (v) { return typeof v === 'number' && isFinite(v) ? v : ''; };
  sh.getRange(at, 1, 1, SWIM_DAK_HEADERS.length).setValues([[SWIM_DAK_GENDERS[row.gender] || row.gender, SWIM_STYLE_NAMES[row.style] || row.style,
    row.distance, swimPoolLabel_({ pool: row.pool, poolUnit: row.poolUnit }), z.n, num(z.elite), num(z.high), num(z.avg), num(z.min), num(z.max),
    !!row.manual, stamp, JSON.stringify(row.values)]]);
  sh.getRange(at, SWIM_DAK_COL.elite + 1, 1, 5).setNumberFormat('0.00');
  sh.getRange(at, SWIM_DAK_COL.manual + 1).setDataValidation(SpreadsheetApp.newDataValidation().requireCheckbox().build());
  sh.getRange(at, SWIM_DAK_COL.n + 1).setNote(swimDakOutNote_(row));
}

function swimDakStamp_() {
  return Utilities.formatDate(new Date(), Session.getScriptTimeZone(), 'dd/MM/yyyy HH:mm');
}

/**
 * (2.30.0) Ο μέσος ΔΑΚ μιας ανάλυσης στη γραμμή του αγωνίσματός της (σε κάθε αποθήκευση): μπαίνει ή αλλάζει, και βγαίνει από άλλη
 * γραμμή (όταν άλλαξε το αγώνισμα, το φύλο ή η πισίνα, ή όταν δεν μετρά πια: DQ, χωρίς χεριές). Τα όρια των γραμμών που άλλαξαν
 * ξαναβγαίνουν. Επιστρέφει πόσες γραμμές άλλαξαν.
 */
function swimDakNote_(ss, race, dak) {
  return swimDakNoteMany_(ss, [{ race: race, dak: dak }]);
}

/** Το ίδιο για πολλές αναλύσεις μαζί (η καταχώριση της βιβλιοθήκης): μία ανάγνωση του φύλλου, κάθε γραμμή που άλλαξε γράφεται μία φορά. */
function swimDakNoteMany_(ss, list) {
  var items = (list || []).filter(function (x) { return x && x.race && x.race.id; }).map(function (x) {
    var ev = swimDakEvent_(x.race);
    return { id: String(x.race.id), ev: ev, value: ev ? swimDak2_(x.dak) : null };
  });
  if (!items.length) return 0;
  var sh = ss.getSheetByName(SWIM_DAK_SHEET);
  // Χωρίς το φύλλο, και τίποτα να γραφτεί (π.χ. μια προπόνηση): δεν φτιάχνεται.
  if (!sh && !items.some(function (x) { return x.value !== null; })) return 0;
  sh = sh || swimDakSheet_(ss);
  var rows = swimDakRows_(sh), byKey = {}, changed = [];
  rows.forEach(function (r) { byKey[r.key] = r; });
  var mark = function (r) { if (changed.indexOf(r) < 0) changed.push(r); };
  items.forEach(function (x) {
    rows.forEach(function (r) {
      var has = Object.prototype.hasOwnProperty.call(r.values, x.id);
      if (x.value !== null && r.key === x.ev.key) {
        if (!has || r.values[x.id] !== x.value) { r.values[x.id] = x.value; mark(r); }
      } else if (has) {
        delete r.values[x.id];
        mark(r);
      }
    });
    if (x.value !== null && !byKey[x.ev.key]) {
      var row = { row: null, key: x.ev.key, gender: x.ev.gender, style: x.ev.style, distance: x.ev.distance, pool: x.ev.pool, poolUnit: x.ev.poolUnit,
        values: {}, manual: false, typed: {} };
      row.values[x.id] = x.value;
      rows.push(row);
      byKey[row.key] = row;
      mark(row);
    }
  });
  var stamp = swimDakStamp_();
  changed.forEach(function (r) { swimDakWriteRow_(sh, r, stamp); });
  return changed.length;
}

/**
 * (2.30.0) Όλες οι ζώνες από την αρχή, από το ευρετήριο: ο μέσος ΔΑΚ κάθε ανάλυσης που μετρά (το JSON της, κατά κομμάτια). Οι γραμμές
 * «Χειροκίνητα» κρατούν τα όριά τους. Επιστρέφει { races, counted, events, withZones, skipped }: (2.31.0) skipped οι αναλύσεις με ΔΑΚ
 * έξω από 5–40, που μένουν στις τιμές (και στη σημείωση της γραμμής τους) αλλά δεν μετρούν.
 */
function swimDakRebuild_(ss) {
  ss = ss || swimReportsSpreadsheet_();
  var index = swimIndexSheet_(ss);
  var last = index.getLastRow();
  var sh = swimDakSheet_(ss);
  var old = swimDakRows_(sh), keep = {};
  old.forEach(function (r) { if (r.manual) keep[r.key] = r; });
  var rows = {}, order = [], races = 0, counted = 0, skipped = 0;
  var CHUNK = 200;
  for (var first = 2; first <= last; first += CHUNK) {
    var n = Math.min(CHUNK, last - first + 1);
    var ids = index.getRange(first, SWIM_IDX.id + 1, n, 1).getValues();
    var texts = index.getRange(first, SWIM_IDX.json + 1, n, 1).getValues();
    for (var i = 0; i < n; i++) {
      var id = String(ids[i][0] === null || ids[i][0] === undefined ? '' : ids[i][0]).trim();
      if (!id || !texts[i][0]) continue;
      races++;
      var race;
      try { race = swimNormalizeRace_(JSON.parse(swimIndexText_(texts[i][0]))); } catch (e) { continue; }
      race.id = id;
      var ev = swimDakEvent_(race);
      if (!ev) continue;
      var dak;
      try { dak = swimDak2_(swimAnalyze_(race).summary.avgDak); } catch (e) { dak = null; }
      if (dak === null) continue;
      if (swimDakValid_(dak)) counted++; else skipped++;
      if (!rows[ev.key]) {
        rows[ev.key] = { row: null, key: ev.key, gender: ev.gender, style: ev.style, distance: ev.distance, pool: ev.pool, poolUnit: ev.poolUnit,
          values: {}, manual: !!keep[ev.key], typed: keep[ev.key] ? keep[ev.key].typed : {} };
        order.push(ev.key);
      }
      rows[ev.key].values[id] = dak;
    }
  }
  // Οι γραμμές «Χειροκίνητα» μένουν και χωρίς αναλύσεις.
  Object.keys(keep).forEach(function (k) {
    if (!rows[k]) { rows[k] = keep[k]; rows[k].values = {}; order.push(k); }
  });
  var styles = ['fs', 'bk', 'br', 'fly', 'im'];
  order.sort(function (a, b) {
    var x = rows[a], y = rows[b];
    return styles.indexOf(x.style) - styles.indexOf(y.style) || x.distance - y.distance || (x.gender < y.gender ? 1 : (x.gender > y.gender ? -1 : 0)) ||
      y.pool - x.pool || (x.poolUnit < y.poolUnit ? -1 : (x.poolUnit > y.poolUnit ? 1 : 0));
  });
  var lastRow = sh.getLastRow();
  if (lastRow >= 2) {
    sh.getRange(2, 1, lastRow - 1, SWIM_DAK_HEADERS.length).clearContent();
    sh.getRange(2, SWIM_DAK_COL.n + 1, lastRow - 1, 1).clearNote();
  }
  swimDakHeaderNotes_(sh);
  var stamp = swimDakStamp_(), withZones = 0;
  order.forEach(function (k, j) {
    var r = rows[k];
    r.row = j + 2;
    swimDakWriteRow_(sh, r, stamp);
    if (swimDakRowZones_(r).elite !== undefined) withZones++;
  });
  return { races: races, counted: counted, events: order.length, withZones: withZones, skipped: skipped };
}

/**
 * (2.30.0) Οι ζώνες του αγωνίσματος ενός αγώνα (ή του ερωτήματος του Kinovea, με style, distance, pool, poolUnit, gender, relay):
 * { n, elite, high, avg, min, max, manual } όταν βγαίνουν, { n } με λίγες αναλύσεις, null όταν δεν μετρά ή δεν υπάρχει το φύλλο.
 */
function swimDakZonesFor_(query, ss, cache) {
  var q = query || {};
  var ev = swimDakEvent_(swimNormalizeRace_({ kind: q.kind, style: q.style, distance: q.distance, relay: q.relay, relayLeg: q.relayLeg, pool: q.pool,
    poolUnit: q.poolUnit, gender: q.gender, dq: q.dq, strokesPer50: q.strokesPer50, checkpoints: [] }));
  if (!ev) return null;
  // (2.33.0) cache: { rows } του φύλλου, διαβασμένες μία φορά για τα τέσσερα σκέλη ενός ομαδικού.
  var rows = cache && cache.rows;
  if (!rows) {
    ss = ss || swimReportsSpreadsheet_();
    var sh = ss.getSheetByName(SWIM_DAK_SHEET);
    if (!sh) return null;
    rows = swimDakRows_(sh);
    if (cache) cache.rows = rows;
  }
  for (var i = 0; i < rows.length; i++) {
    if (rows[i].key !== ev.key) continue;
    var z = swimDakRowZones_(rows[i]);
    if (z.elite === undefined) return { n: z.n };
    return { n: z.n, elite: z.elite, high: z.high, avg: z.avg, min: z.min, max: z.max, manual: !!z.manual };
  }
  return { n: 0 };
}

/**
 * (2.33.0) Οι ζώνες ΔΑΚ των τεσσάρων σκελών ενός ομαδικού (το ερώτημα του Kinovea: style, distance του ομαδικού, pool, poolUnit, gender
 * της ομάδας, legGenders: το φύλο του κολυμβητή κάθε σκέλους όταν είναι γνωστό): για κάθε σκέλος οι ζώνες του ατομικού αγωνίσματος με
 * το στυλ του σκέλους (στη μικτή: ύπτιο, πρόσθιο, πεταλούδα, ελεύθερο), την απόσταση του σκέλους και το φύλο του κολυμβητή (αλλιώς της
 * ομάδας). [z1, z2, z3, z4] (κάθε ένα όπως το swimDakZonesFor_: null όταν δεν μετρά), null όταν δεν είναι ομαδικό τεσσάρων σκελών.
 */
function swimDakLegZones_(query, ss) {
  var q = query || {};
  var D = swimNum_(q.distance);
  if (!q.relay || !(D >= 4) || D % 4 !== 0 || q.kind === 'training') return null;
  var L = D / 4;
  var genders = Array.isArray(q.legGenders) ? q.legGenders : [];
  ss = ss || swimReportsSpreadsheet_();
  var out = [], cache = {};
  for (var n = 1; n <= 4; n++) {
    var style = swimStyleAt_({ style: q.style, relay: true, distance: D }, n * L);
    var gender = swimGenderCode_(genders[n - 1]) || swimGenderCode_(q.gender);
    out.push(swimDakZonesFor_({ kind: 'race', style: style, distance: L, relay: false, pool: q.pool, poolUnit: q.poolUnit, gender: gender }, ss, cache));
  }
  return out;
}

/**
 * (2.30.0) Το PB «auto» ενός αγώνα όπως το βρίσκει το PDF (swimAutoPb_): από τις αναλύσεις του αθλητή στο αγώνισμα (swimAnalysesFor_, με τον
 * καλύτερο χρόνο πρώτα) η πρώτη με χρόνο και όχι μεταγενέστερη από τον αγώνα: { id, dak } ή null.
 */
function swimDakAutoPb_(q, list) {
  var day = swimDateKey_(q && q.date);
  for (var i = 0; i < (list || []).length; i++) {
    if (!list[i].finalTime) continue;
    var d = swimDateKey_(list[i].date);
    if (day !== null && d !== null && d > day) continue;
    return { id: list[i].id, dak: list[i].dak === undefined ? null : list[i].dak };
  }
  return null;
}

/** Μενού: οι ζώνες από όλες τις αναλύσεις και το φύλλο τους. */
function swimOpenDakZones() {
  var ss = swimReportsSpreadsheet_();
  var res = swimDakRebuild_(ss);
  var sh = swimDakSheet_(ss);
  var url = ss.getUrl() + '#gid=' + sh.getSheetId();
  var html = '<div style="font-family:Arial;font-size:13px;line-height:1.5">' +
    '<p><a href="' + url + '" target="_blank">Άνοιγμα του φύλλου "' + SWIM_DAK_SHEET + '"</a></p>' +
    '<p>Από ' + res.counted + ' αναλύσεις (από τις ' + res.races + ' του ευρετηρίου): ' + res.events + ' αγωνίσματα, τα ' + res.withZones +
    ' με ζώνες (από ' + SWIM_DAK_MIN + ' αναλύσεις και πάνω).</p>' +
    (res.skipped ? '<p>' + (res.skipped === 1 ? '1 ανάλυση' : res.skipped + ' αναλύσεις') + ' με ΔΑΚ έξω από ' + SWIM_DAK_VALID.min + '–' + SWIM_DAK_VALID.max +
      (res.skipped === 1 ? ' δεν μετρά (λάθος της ανάλυσης): το Race ID της είναι στη σημείωση του κελιού «Αναλύσεις» της γραμμής της.' :
        ' δεν μετρούν (λάθη των αναλύσεων): τα Race ID τους είναι στις σημειώσεις του κελιού «Αναλύσεις» των γραμμών τους.') + '</p>' : '') +
    '<p>ELITE ως το καλύτερο 10%, ΥΨΗΛΟ ως το 25%, ΜΕΤΡΙΟ ως το 75%, πάνω από αυτό ΧΑΜΗΛΟ (μικρότερος ΔΑΚ = καλύτερα). ' +
    'Με «Χειροκίνητα» τα όρια μιας γραμμής μένουν όπως τα γράφεις. Κάθε νέα ανάλυση ενημερώνει τη γραμμή της.</p></div>';
  SpreadsheetApp.getUi().showModalDialog(HtmlService.createHtmlOutput(html).setWidth(520).setHeight(res.skipped ? 330 : 260), 'Ζώνες ΔΑΚ');
}

// ---------------------------------------------------------------------------------------------
// Ευρετήριο αγώνων
// ---------------------------------------------------------------------------------------------

var SWIM_INDEX_HEADERS = ['Race ID', 'Φύλλο', 'Αθλητής', 'Μητρώο', 'Αγώνισμα', 'Απόσταση', 'Φάση', 'Διοργάνωση', 'Ημερομηνία', 'Τελικός χρόνος', 'Ενημέρωση', 'Βίντεο', 'SheetId', 'Layout', 'JSON'];
var SWIM_IDX = { id: 0, link: 1, event: 4, updated: 10, sheetId: 12, layout: 13, json: 14 };

function swimIndexSheet_(ss) {
  var sh = ss.getSheetByName(SWIM_INDEX_SHEET);
  if (!sh) {
    sh = ss.insertSheet(SWIM_INDEX_SHEET, 0);
    sh.getRange(1, 1, 1, SWIM_INDEX_HEADERS.length).setValues([SWIM_INDEX_HEADERS])
      .setFontWeight('bold').setBackground(SWIM_COLORS.header);
    sh.setFrozenRows(1);
    sh.setColumnWidth(1, 120);
    sh.setColumnWidth(2, 220);
    sh.hideColumns(SWIM_IDX.sheetId + 1, 3);
  }
  return sh;
}

/** Η γραμμή του ευρετηρίου για ένα Race ID (διαβάζει μόνο τη στήλη των id, όχι τα JSON). */
function swimIndexRow_(index, id) {
  var last = index.getLastRow();
  if (last < 2 || !id) return null;
  var ids = index.getRange(2, SWIM_IDX.id + 1, last - 1, 1).getValues();
  for (var i = 0; i < ids.length; i++) if (String(ids[i][0]) === String(id)) return i + 2;
  return null;
}

function swimFindIndexEntry_(index, id) {
  var row = swimIndexRow_(index, id);
  if (!row) return null;
  var data = index.getRange(row, 1, 1, SWIM_INDEX_HEADERS.length).getValues()[0];
  var prevBase = null;
  try { prevBase = swimSheetBaseName_(swimNormalizeRace_(JSON.parse(swimIndexText_(data[SWIM_IDX.json])))); } catch (e) { prevBase = null; }
  return { row: row, sheetId: String(data[SWIM_IDX.sheetId]), layoutSig: String(data[SWIM_IDX.layout]), prevBaseName: prevBase };
}

function swimSheetById_(ss, id) {
  var sheets = ss.getSheets();
  for (var i = 0; i < sheets.length; i++) if (String(sheets[i].getSheetId()) === String(id)) return sheets[i];
  return null;
}

function swimSaveIndexEntry_(index, entry, race, sheet, signature, finalTime) {
  var sheetName = sheet.getName();
  var link = '=HYPERLINK("#gid=' + sheet.getSheetId() + '","' + sheetName.replace(/"/g, '""') + '")';
  var raw = swimIndexCell_(race);
  var rowValues = [race.id, link, race.athlete, race.athleteId, swimIndexEventLabel_(race), race.distanceLabel,
    race.round, race.competition, race.date, finalTime === '' || finalTime === null || finalTime === undefined ? '' : finalTime,
    Utilities.formatDate(new Date(), Session.getScriptTimeZone(), 'dd/MM/yyyy HH:mm'), race.video, String(sheet.getSheetId()), signature, raw];
  var r = entry ? entry.row : index.getLastRow() + 1;
  index.getRange(r, 1, 1, rowValues.length).setValues([rowValues]);
  swimTouchIndexStamp_();
}

/**
 * "fs", "medley relay", "fs σκέλος", "τεχνική fs": η στήλη Αγώνισμα του ευρετηρίου (και το φίλτρο της λίστας PB).
 * Τα σκέλη σκυταλοδρομιών (εκκίνηση με αλλαγή) έχουν δική τους ετικέτα, ώστε να μη μπαίνουν στα PB των ατομικών αγωνισμάτων.
 */
function swimIndexEventLabel_(race) {
  var label = (SWIM_STYLE_LABELS[race.style] || race.style) + (race.relay ? ' relay' : '') + (race.relayLeg ? ' σκέλος' : '');
  return race.kind === 'training' ? 'τεχνική ' + label : label;
}

/** Ό,τι χωρά σε ένα κελί του Google Sheet (όριο 50.000 χαρακτήρων). */
var SWIM_CELL_MAX = 49000;

/** Η αρχή ενός συμπιεσμένου κελιού του ευρετηρίου (gzip, base64). */
var SWIM_PACK_PREFIX = 'gz:';

/**
 * 2.17.1: το JSON μιας ανάλυσης για το κελί της στο ευρετήριο. Όπως είναι όταν χωρά (σχεδόν πάντα)· αλλιώς ολόκληρο, συμπιεσμένο
 * (gzip σε base64, 4-6 φορές μικρότερο: τίποτα δεν χάνεται)· και μόνο αν ούτε έτσι χωρά, με λιγότερα στοιχεία (swimCompactRace_).
 * Ως την 2.17.0 μια τεχνική ανάλυση με πολλές προσπάθειες και αξιολογήσεις (π.χ. 6 εκκινήσεις και 6 στροφές με το φύλλο κριτηρίων)
 * περνούσε το όριο ακόμη και με λιγότερα στοιχεία και η καταχώρισή της σταματούσε με σφάλμα του Sheets· όσες χωρούσαν με λιγότερα
 * στοιχεία έχαναν τα στιγμιότυπά τους από το ευρετήριο (η επόμενη ανάλυση του αθλητή δεν είχε τι να δείξει δίπλα στα δικά της).
 */
function swimIndexCell_(race) {
  var raw = JSON.stringify(race);
  if (raw.length <= SWIM_CELL_MAX) return raw;
  var packed = swimPackText_(raw);
  if (packed && packed.length <= SWIM_CELL_MAX) return packed;
  // Ούτε συμπιεσμένο: φεύγουν με τη σειρά τα λιγότερο αναγκαία, ώσπου να χωρέσει (όπως είναι, αλλιώς συμπιεσμένο).
  var compact = swimCompactRace_(race, swimCellSize_);
  raw = JSON.stringify(compact);
  if (raw.length <= SWIM_CELL_MAX) return raw;
  packed = swimPackText_(raw);
  return packed && packed.length <= SWIM_CELL_MAX ? packed : raw;
}

/** Πόσους χαρακτήρες πιάνει στο κελί (όπως είναι όταν χωρά, αλλιώς συμπιεσμένο). */
function swimCellSize_(o) {
  var raw = JSON.stringify(o);
  if (raw.length <= SWIM_CELL_MAX) return raw.length;
  var packed = swimPackText_(raw);
  return packed ? packed.length : raw.length;
}

/** Κείμενο συμπιεσμένο για ένα κελί: «gz:» και το gzip του σε base64 (null: δεν έγινε). */
function swimPackText_(text) {
  try {
    var blob = Utilities.gzip(Utilities.newBlob(String(text), 'application/json', 'race.json'));
    return SWIM_PACK_PREFIX + Utilities.base64Encode(blob.getBytes());
  } catch (e) {
    return null;
  }
}

/** Το κείμενο ενός κελιού του ευρετηρίου όπως γράφτηκε: το συμπιεσμένο ανοίγει, το άλλο μένει όπως είναι. */
function swimIndexText_(cell) {
  var text = String(cell === null || cell === undefined ? '' : cell);
  if (text.indexOf(SWIM_PACK_PREFIX) !== 0) return text;
  var bytes = Utilities.base64Decode(text.substring(SWIM_PACK_PREFIX.length));
  return Utilities.ungzip(Utilities.newBlob(bytes, 'application/x-gzip', 'race.json.gz')).getDataAsString();
}

/**
 * Έλεγχος της συμπίεσης από τον επεξεργαστή του Apps Script (Εκτέλεση → swimPackCheck): ένα μεγάλο κείμενο με ελληνικά συμπιέζεται,
 * ανοίγει και βγαίνει ίδιο. Δεν γράφει πουθενά.
 */
function swimPackCheck() {
  var parts = [];
  for (var i = 0; i < 4000; i++) parts.push('{"α":"Στροφή ' + i + '","t":' + (i * 0.137).toFixed(3) + '}');
  var text = '[' + parts.join(',') + ']';
  var packed = swimPackText_(text);
  var same = packed !== null && swimIndexText_(packed) === text;
  var message = 'swimPackCheck ' + SWIM_VERSION + ': ' + text.length + ' → ' + (packed ? packed.length : 'χωρίς συμπίεση') + ' χαρακτήρες, ' +
    (same ? 'ίδιο κείμενο μετά το άνοιγμα (εντάξει)' : 'ΔΙΑΦΟΡΕΤΙΚΟ κείμενο μετά το άνοιγμα');
  try { console.log(message); } catch (e) { /* χωρίς κονσόλα */ }
  return message;
}

/**
 * Πολύ μεγάλος αγώνας για ένα κελί (όριο 50.000 χαρακτήρων, π.χ. 1500μ. με όλες τις χεριές): κρατάμε ό,τι χρειάζεται
 * για να ξαναφτιαχτεί το φύλλο, με τους χρόνους σε 2 δεκαδικά και χωρίς τα στιγμιότυπα πέρα από τα στοιχεία τους.
 * 2.17.1: size(o): πόσο πιάνει στο κελί (χωρίς αυτό: το JSON όπως είναι)· μετράει και το συμπιεσμένο (swimIndexCell_).
 */
function swimCompactRace_(race, size) {
  var big = function (o) { return (size ? size(o) : JSON.stringify(o).length) > SWIM_CELL_MAX; };
  var c = JSON.parse(JSON.stringify(race));
  var r2 = function (arr) { return (arr || []).map(function (t) { return Math.round(t * 100) / 100; }); };
  ['strokes', 'kicks', 'breakouts', 'feetOff', 'entries'].forEach(function (k) { c[k] = r2(c[k]); });
  if (big(c) && c.tech)
    c.tech.snapshots = (c.tech.snapshots || []).map(function (s) { return { id: s.id, t: s.t, phase: s.phase, stage: s.stage, event: s.event, comment: String(s.comment || '').substring(0, 500), fileId: s.fileId, eliteFileId: s.eliteFileId, eliteLabel: s.eliteLabel }; });
  // 2.15.0: ακόμα πολύ μεγάλος (π.χ. 1500μ. με τελικό, αναφορά και στιγμιότυπα): φεύγουν με τη σειρά τα λιγότερο αναγκαία για να
  // ξαναφτιαχτεί το φύλλο, οι μετρήσεις του αγώνα (οι δελφινισμοί) στο τέλος, ώστε η καταχώριση να μη σταματά (ένα κελί πάνω από
  // 50.000 χαρακτήρες δεν γράφεται)· ό,τι έφυγε λέγεται (compacted). 2.17.1: στο τέλος και της τεχνικής ανάλυσης (τα κείμενα των
  // φύλλων κριτηρίων, οι αξιολογήσεις, οι γωνίες), ώστε να χωρά πάντα.
  var drops = [
    ['tech.comments', function () { if (c.tech && c.tech.snapshots) c.tech.snapshots.forEach(function (s) { s.comment = ''; }); }],
    ['finals.metrics', function () { if (c.finals) delete c.finals.metrics; }],
    ['finals', function () { delete c.finals; }],
    ['tech.snapshots', function () { if (c.tech) c.tech.snapshots = []; }],
    ['reference', function () { delete c.reference; }],
    ['kicks', function () { c.kicks = []; }],
    ['tech.sheets', function () { if (c.tech) c.tech.sheets = {}; }],
    ['tech.evals', function () { if (c.tech) c.tech.evals = []; }],
    ['tech.angles', function () { if (c.tech) c.tech.angles = []; }],
    ['strokes', function () { c.strokes = []; }]
  ];
  for (var i = 0; i < drops.length && big(c); i++) {
    drops[i][1]();
    c.compacted = (c.compacted || []).concat([drops[i][0]]);
  }
  return c;
}

function swimSheetBaseName_(race) {
  var styleLabel = SWIM_STYLE_LABELS[race.style] || race.style;
  var unit = race.poolUnit === 'yd' ? 'y' : '';
  var parts = race.kind === 'training'
    ? [race.athlete || 'Προπόνηση', 'Τεχνική', styleLabel, race.date]
    : [race.athlete || 'Αγώνας', race.distanceLabel + unit + styleLabel, race.pool === 25 ? (unit ? 'SCY' : 'SCM') : '', race.round];
  var name = parts.filter(function (p) { return p; }).join(' ').replace(/[\[\]\*\?\/\\:]/g, ' ').replace(/\s+/g, ' ').trim();
  if (name.length > 80) name = name.substring(0, 80).trim();
  if (name === SWIM_INDEX_SHEET) name += ' 1';
  return name;
}

function swimNameRoot_(name) {
  return String(name).replace(/ \(\d+\)$/, '');
}

function swimUniqueSheetName_(ss, base, self) {
  var name = base, i = 2;
  while (true) {
    var existing = ss.getSheetByName(name);
    if (!existing || (self && existing.getSheetId() === self.getSheetId())) return name;
    name = base + ' (' + i + ')';
    i++;
  }
}

// ---------------------------------------------------------------------------------------------
// PDF
// ---------------------------------------------------------------------------------------------

function swimReportFolder_() {
  var it = DriveApp.getFoldersByName(SWIM_REPORT_FOLDER);
  return it.hasNext() ? it.next() : DriveApp.createFolder(SWIM_REPORT_FOLDER);
}

/**
 * PDF του φύλλου στον φάκελο των reports. area { rows, cols }: η περιοχή που τυπώνεται (από το layout), ώστε το
 * πλάτος της σελίδας να είναι ακριβώς οι στήλες του report και οι σελίδες να πέφτουν εκεί που υπολογίστηκαν.
 * quick (2.8.0): η πρώτη σελίδα «Με μια ματιά» (swimBuildQuickLook_), πριν από την αναφορά, σε αντίγραφο του φύλλου.
 */
function swimExportPdf_(ss, sheet, area, fresh, quick, suffix, strict) {
  if (!sheet) throw new Error(swimT_('Δεν βρέθηκε το φύλλο για PDF.'));
  SpreadsheetApp.flush();
  swimPrepareCharts_(sheet, fresh);
  // Το Google δεν σχεδιάζει πάντα στο PDF τα γραφήματα ενός φύλλου που δεν είναι ανοιχτό: κάθε γράφημα μπαίνει ως εικόνα
  // στη θέση του για την εξαγωγή, και μετά επιστρέφει.
  // 2.11.0: οι σελίδες των μερών που ζητήθηκαν (swimPdfPages_): στην αρχή η σύντομη ανάλυση ή η «Με μια ματιά» της 2.8.0, στο τέλος
  // της πλήρους τα σχόλια. Ένα αντικείμενο της 2.8.0 (μόνο η πρώτη σελίδα) μετρά ως πλήρης ανάλυση με αυτήν.
  var pages = quick && quick.parts ? quick : { parts: { short: false, full: true }, v1: quick || null, v2: null, notes: null };
  var top = pages.v2 || pages.v1;
  if (top && !(area && area.rows > 0 && top.cols === area.cols)) top = null;
  var onlyShort = !!(top && top === pages.v2 && !pages.parts.full);
  var tail = onlyShort ? null : pages.notes;
  var blob = null, made = { quick: false, short: false, notes: false };
  if ((top || tail) && area && area.rows > 0) {
    // Σε ένα αντίγραφο του φύλλου· ό,τι κι αν αποτύχει εκεί, το PDF όπως πριν (μόνο η αναφορά).
    var copy = null;
    try {
      copy = swimPdfCopySheet_(ss, sheet, top, tail, area);
      var print = { rows: onlyShort ? copy.top : area.rows + copy.top + copy.tail, cols: area.cols };
      swimChartsAsImages_(copy.sheet, print);
      blob = swimPdfFetch_(swimPdfUrl_(ss, copy.sheet, print));
      made = { quick: copy.top > 0, short: copy.top > 0 && top === pages.v2, notes: copy.tail > 0 };
    } catch (e) {
      blob = null;
    } finally {
      if (copy) {
        try { ss.deleteSheet(copy.sheet); } catch (e2) { /* σβήνεται την επόμενη φορά */ }
      }
    }
  }
  // 2.12.0 (strict): η σύντομη ανάλυση σε δικό της αρχείο δεν γίνεται ποτέ η αναφορά.
  if (!blob && strict) throw new Error(swimT_('Η σύντομη ανάλυση δεν έγινε.'));
  if (!blob) {
    var swapped = [];
    try {
      swapped = swimChartsAsImages_(sheet, area);
      blob = swimPdfFetch_(swimPdfUrl_(ss, sheet, area));
    } finally {
      swimRestoreCharts_(sheet, swapped);
    }
  }
  var fileName = sheet.getName() + (suffix || '') + '.pdf';
  var folder = swimReportFolder_();
  var old = folder.getFilesByName(fileName);
  while (old.hasNext()) old.next().setTrashed(true);
  var file = folder.createFile(blob.setName(fileName));
  var result = { url: file.getUrl(), name: fileName, id: file.getId() };
  // Το ίδιο το PDF (2.10.0), για το «Αρχεία Αθλητών/τριων» και το πακέτο αποστολής: όχι στο JSON της απάντησης.
  Object.defineProperty(result, 'blob', { value: blob, enumerable: false });
  // Για το Kinovea: η πρώτη σελίδα έγινε ή όχι (ζητήθηκε αλλά δεν έγινε: false)· 2.11.0: και η σύντομη ανάλυση και τα σχόλια.
  if (quick) {
    result.quick = made.quick;
    if (pages.parts.short) result.short = made.short;
    if (pages.notes) result.notes = made.notes;
  }
  return result;
}

/**
 * 2.12.0: τα PDF ενός αγώνα (made: η απάντηση του swimUpsertRace_): { pdf: η πλήρης ανάλυση (ή ό,τι ζητήθηκε σε ένα αρχείο),
 * short: με «σε δύο αρχεία» η σύντομη ανάλυση σε δικό της αρχείο (« - Σύντομη ανάλυση.pdf»), αλλιώς null· shortFailed: ζητήθηκε αλλά
 * δεν έγινε }. Το KOE App («Αρχεία Αθλητών/τριων») και η σύνοψη παίρνουν το πρώτο.
 */
function swimExportPdfs_(ss, made) {
  var sheet = swimSheetById_(ss, made.sheetId);
  var out = { pdf: swimExportPdf_(ss, sheet, made.print, made.rebuilt, made.quick), short: null, shortFailed: false };
  if (made.separate) {
    if (made.quickShort) {
      try {
        out.short = swimExportPdf_(ss, sheet, made.print, false, made.quickShort, swimT_(' - Σύντομη ανάλυση'), true);
      } catch (e) {
        out.short = null;
      }
    }
    out.shortFailed = !out.short;
  }
  return out;
}

/**
 * 2.22.0: οι σελίδες του report της 2ης έκδοσης (SwimReportV2.gs) για τα μέρη που ζητήθηκαν: { html: το PDF (η πλήρης ανάλυση, που
 * αρχίζει με τις σελίδες της σύντομης· μόνο η σύντομη: οι τρεις πρώτες σελίδες), htmlShort: με «σε δύο αρχεία» η σύντομη χωριστά,
 * pages, pagesShort, title }. src: ό,τι έφτιαξε το swimUpsertRace_ (v2src). 2.26.0: slides (το πακέτο αποστολής τις ζητά): και οι
 * διαφάνειες του αγώνα, { html, video, social }, των σελίδων του PDF (μόνο η σύντομη: οι δικές της)· ένα σφάλμα τους δεν χαλά το PDF.
 */
function swimV2Pages_(src, parts, slides) {
  var extras = src.extras || {};
  // (2.28.0) Ομαδικό με τους κολυμβητές του: το ατομικό ρεκόρ του καθενός για τη σελίδα της εκκίνησης στη σκυτάλη.
  if (swimIsRelayOfFour_(src.race) && src.race.relayLegs && src.race.relayLegs.length && !extras.relayPbs) {
    try { extras.relayPbs = swimRelayPbs_(src.race); } catch (e) { extras.relayPbs = null; }
  }
  var x = SwimV2.fromScript(src.race, src.analysis, extras);
  var p = parts || { short: false, full: true };
  var onlyShort = !!p.short && !p.full;
  var main = SwimV2.document(x, onlyShort ? { short: 3 } : {});
  var out = { html: main.html, pages: main.pages, title: main.title, version: SWIM_VERSION };
  if (p.separate && p.short && p.full) {
    var sh = SwimV2.document(x, { short: 3 });
    out.htmlShort = sh.html;
    out.pagesShort = sh.pages;
  }
  if (slides && typeof SwimV2.slides === 'function') {
    try {
      var sl = SwimV2.slides(x, onlyShort ? { short: 3 } : {});
      out.slides = { html: sl.html, video: sl.video, social: sl.social };
    } catch (err) {
      out.slidesError = String(err && err.message ? err.message : err);
      try { console.log('swim slides ' + (err && err.stack ? err.stack : out.slidesError)); } catch (e) { /* χωρίς καταγραφή */ }
    }
  }
  return out;
}

/**
 * 2.22.0: το PDF της 2ης έκδοσης που τύπωσε το Kinovea (req.pdf, και req.pdfShort με «σε δύο αρχεία», base64) στον φάκελο των
 * reports με το όνομα του φύλλου του αγώνα (στη θέση του προηγούμενου), όπως το PDF του φύλλου: στη σύνοψη, στο «Αρχεία
 * Αθλητών/τριων» του KOE App και, για το πακέτο αποστολής, το ίδιο το PDF και τα email των προπονητών.
 */
function swimStorePdfV2_(req) {
  var raw = req.race || {};
  var raceId = String(req.raceId || raw.id || '');
  if (!raceId) throw new Error(swimT_('Λείπει το id του αγώνα.'));
  var ss = swimReportsSpreadsheet_();
  var entry = swimFindIndexEntry_(swimIndexSheet_(ss), raceId);
  var sheet = entry && entry.sheetId ? swimSheetById_(ss, entry.sheetId) : null;
  if (!sheet) throw new Error(swimT_('Δεν βρέθηκε το report του αγώνα: πρώτα «Αποστολή τώρα».'));
  var save = function (data, suffix) {
    var bytes = Utilities.base64Decode(String(data || ''));
    // Ένα PDF αρχίζει με «%PDF» (37 80 68 70): ό,τι άλλο δεν μπαίνει στη θέση του report.
    if (!bytes || bytes.length < 1000 || bytes[0] !== 37 || bytes[1] !== 80 || bytes[2] !== 68 || bytes[3] !== 70) {
      throw new Error(swimT_('Το PDF που ήρθε από το Kinovea δεν είναι έγκυρο.'));
    }
    var fileName = sheet.getName() + (suffix || '') + '.pdf';
    var folder = swimReportFolder_();
    var old = folder.getFilesByName(fileName);
    while (old.hasNext()) old.next().setTrashed(true);
    var blob = Utilities.newBlob(bytes, 'application/pdf', fileName);
    var file = folder.createFile(blob);
    var out = { url: file.getUrl(), name: fileName, id: file.getId(), v2: true };
    Object.defineProperty(out, 'blob', { value: blob, enumerable: false });
    return out;
  };
  var result = { ok: true, version: SWIM_VERSION, raceId: raceId, sheetId: sheet.getSheetId(), sheetName: sheet.getName(),
    sheetUrl: ss.getUrl() + '#gid=' + sheet.getSheetId() };
  result.pdf = save(req.pdf, '');
  if (req.pdfShort) {
    try {
      result.pdfShort = save(req.pdfShort, swimT_(' - Σύντομη ανάλυση'));
    } catch (e) {
      result.pdfShortFailed = true;
    }
  }
  swimSetSummaryPdf_(raceId, result.pdf.url);
  var athleteRec = swimRegistryRecordSafe_(raw);
  if (req.archive !== false) result.archive = swimArchiveRaceReport_(raw, result.pdf, result.pdf.blob);
  if (req.coaches) result.coaches = swimRaceCoaches_(raw, athleteRec);
  if (req.pdfData) {
    result.pdf.data = String(req.pdf);
    if (result.pdfShort) result.pdfShort.data = String(req.pdfShort);
  }
  return result;
}

/**
 * Πριν από το PDF: οι τιμές κάθε γραφήματος υπολογίζονται (διαβάζονται από το φύλλο) και, αν τα γραφήματα μόλις
 * φτιάχτηκαν, λίγη αναμονή ώστε το Google να τα έχει σχεδιάσει· αλλιώς μπορεί να βγουν άδεια στο PDF.
 */
function swimPrepareCharts_(sheet, fresh) {
  var charts = [];
  try { charts = sheet.getCharts(); } catch (e) { return; }
  // Με όλα τα γραφήματα ως εικόνες του Kinovea δεν υπάρχει τίποτα να περιμένει.
  if (!charts.length) return;
  try {
    charts.forEach(function (chart) { chart.getRanges().forEach(function (range) { range.getValues(); }); });
  } catch (e) { /* τα γραφήματα σχεδιάζονται όπως είναι */ }
  if (fresh) Utilities.sleep(4000);
}

/**
 * Κάθε γράφημα του φύλλου ως εικόνα (σχεδιασμένη από το ίδιο το Google, με τις τιμές του) στη θέση του, και το γράφημα έξω
 * από την περιοχή που τυπώνεται. Επιστρέφει ό,τι χρειάζεται για να γυρίσουν πίσω (swimRestoreCharts_).
 */
function swimChartsAsImages_(sheet, area) {
  var swapped = [];
  if (!area || !(area.rows > 0)) return swapped;
  var park = area.rows + 30;
  try {
    if (sheet.getMaxRows() < park + 40) sheet.insertRowsAfter(sheet.getMaxRows(), park + 40 - sheet.getMaxRows());
  } catch (e) { return swapped; }
  sheet.getCharts().forEach(function (chart) {
    var image = null;
    try {
      var info = chart.getContainerInfo();
      var options = chart.getOptions();
      var w = Number(options.get('width')) || SWIM_PAIR.width, h = Number(options.get('height')) || SWIM_CHART_H;
      var blob = chart.getAs('image/png');
      image = sheet.insertImage(blob, info.getAnchorColumn(), info.getAnchorRow(), info.getOffsetX(), info.getOffsetY());
      image.setWidth(w).setHeight(h);
      var item = { image: image, row: info.getAnchorRow(), col: info.getAnchorColumn(), x: info.getOffsetX(), y: info.getOffsetY(), chart: chart };
      sheet.updateChart(chart.modify().setPosition(park, 1, 0, 0).build());
      item.parked = true;
      swapped.push(item);
    } catch (e) {
      // Το γράφημα μένει όπως είναι (και η εικόνα του, αν μπήκε, φεύγει).
      try { if (image) image.remove(); } catch (e2) { /* τίποτα */ }
    }
  });
  if (swapped.length) SpreadsheetApp.flush();
  return swapped;
}

function swimRestoreCharts_(sheet, swapped) {
  (swapped || []).forEach(function (s) {
    try { s.image.remove(); } catch (e) { /* τίποτα */ }
    if (!s.parked) return;
    try {
      var chart = sheet.getCharts().filter(function (c) { return c.getChartId && s.chart.getChartId && c.getChartId() === s.chart.getChartId(); })[0] || s.chart;
      sheet.updateChart(chart.modify().setPosition(s.row, s.col, s.x, s.y).build());
    } catch (e) { /* μένει έξω από την περιοχή του PDF */ }
  });
}

/** A4 κατακόρυφα, περιθώρια σε ίντσες: τα ίδια στην εξαγωγή και στον υπολογισμό των σελίδων. */
var SWIM_PDF = { width: 8.27, height: 11.69, top: 0.40, bottom: 0.40, left: 0.25, right: 0.25, footer: 0.24 };
/** Αλλάζει όταν αλλάζουν οι ρυθμίσεις της σελίδας ή η μέτρηση: το ύψος της σελίδας ξαναμετριέται μία φορά. */
var SWIM_PDF_CALIBRATION = 1;
var SWIM_PDF_CALIBRATION_SHEET = '_swim_pdf_pages';

function swimPdfUrl_(ss, sheet, area) {
  var p = SWIM_PDF;
  var url = 'https://docs.google.com/spreadsheets/d/' + ss.getId() + '/export?format=pdf&gid=' + sheet.getSheetId() +
    '&size=A4&portrait=true&fitw=true&gridlines=false&printtitle=false&sheetnames=false&pagenum=CENTER&fzr=false' +
    '&top_margin=' + p.top.toFixed(2) + '&bottom_margin=' + p.bottom.toFixed(2) +
    '&left_margin=' + p.left.toFixed(2) + '&right_margin=' + p.right.toFixed(2) + '&horizontal_alignment=CENTER';
  if (area && area.rows > 0 && area.cols > 0) url += '&r1=0&c1=0&r2=' + area.rows + '&c2=' + area.cols;
  return url;
}

function swimPdfFetch_(url) {
  var options = { headers: { Authorization: 'Bearer ' + ScriptApp.getOAuthToken() }, muteHttpExceptions: true };
  var resp = UrlFetchApp.fetch(url, options);
  // Πολλές εξαγωγές στη σειρά: το Google ζητά λίγη αναμονή.
  for (var i = 1; i <= 3 && resp.getResponseCode() === 429; i++) {
    Utilities.sleep(1500 * i);
    resp = UrlFetchApp.fetch(url, options);
  }
  if (resp.getResponseCode() !== 200) throw new Error(swimTF_('Αποτυχία εξαγωγής PDF (HTTP {0}).', resp.getResponseCode()));
  return resp.getBlob();
}

/** Πλήθος σελίδων ενός PDF: το /Count του δέντρου σελίδων ή, αλλιώς, τα αντικείμενα /Type /Page. */
function swimPdfPageCount_(blob) {
  var text = blob.getDataAsString('ISO-8859-1');
  var count = 0, m;
  var re = /\/Type\s*\/Pages\b[^>]*?\/Count\s+(\d+)|\/Count\s+(\d+)[^>]*?\/Type\s*\/Pages\b/g;
  while ((m = re.exec(text))) count = Math.max(count, Number(m[1] || m[2]));
  if (count > 0) return count;
  var pages = text.match(/\/Type\s*\/Page(?![A-Za-z])/g);
  return pages ? pages.length : 0;
}

/**
 * Ύψος σελίδας από τις διαστάσεις του A4 (px του φύλλου, για πλάτος width px): το PDF μετρά και 1 px ανά στήλη και
 * κρατά ~0.24'' για τον αριθμό της σελίδας (από ένα PDF του Google Sheets). Η μέτρηση (swimCalibratePdf_) το διορθώνει.
 */
function swimPdfEstimatedHeight_(width) {
  var p = SWIM_PDF;
  return Math.floor((width + 15) * (p.height - p.top - p.bottom - p.footer) / (p.width - p.left - p.right));
}

function swimPdfStored_(width) {
  try { return JSON.parse(swimProps_().getProperty('SWIM_PDF_PAGE_' + width) || 'null'); } catch (e) { return null; }
}

/**
 * Ύψος μιας σελίδας του PDF σε px του φύλλου, για report πλάτους width px. Μετριέται μία φορά από το ίδιο το Google
 * (swimCalibratePdf_) και κρατιέται στις ιδιότητες του script. Αν η μέτρηση αποτύχει, ο υπολογισμός από το A4
 * (και νέα δοκιμή μετά από μία ώρα).
 */
function swimPdfPageHeight_(ss, width) {
  var stored = swimPdfStored_(width);
  if (stored && stored.v === SWIM_PDF_CALIBRATION && stored.h > 0) return stored.h;
  if (stored && stored.v === SWIM_PDF_CALIBRATION && stored.failed && Date.now() - stored.failed < 3600 * 1000)
    return swimPdfEstimatedHeight_(width);
  var h = null, error = '';
  try { h = swimCalibratePdf_(ss, width); } catch (e) { error = String(e && e.message ? e.message : e); }
  var props = swimProps_();
  if (h > 0) {
    props.setProperty('SWIM_PDF_PAGE_' + width, JSON.stringify({ v: SWIM_PDF_CALIBRATION, h: h, est: swimPdfEstimatedHeight_(width), at: new Date().toISOString() }));
    return h;
  }
  props.setProperty('SWIM_PDF_PAGE_' + width, JSON.stringify({ v: SWIM_PDF_CALIBRATION, failed: Date.now(), error: error || 'άγνωστο πλήθος σελίδων' }));
  return swimPdfEstimatedHeight_(width);
}

/**
 * Μέτρηση της σελίδας: σε ένα προσωρινό φύλλο με στήλες του ίδιου πλάτους, με όσες εξαγωγές PDF χρειάζονται (~12),
 * βρίσκει πόσες γραμμές των 21 px και πόσα px ακόμη χωρούν σε μία σελίδα (ακρίβεια 1 px). Το φύλλο σβήνεται στο τέλος.
 */
function swimCalibratePdf_(ss, width) {
  // Προσωρινό φύλλο με δικό του όνομα· όσα έμειναν από διακοπή (πάνω από 10 λεπτά) σβήνονται.
  var now = Date.now(), prefix = SWIM_PDF_CALIBRATION_SHEET + '_';
  ss.getSheets().forEach(function (s) {
    var name = s.getName();
    if (name.indexOf(prefix) === 0 && now - Number(name.substring(prefix.length)) > 10 * 60 * 1000) {
      try { ss.deleteSheet(s); } catch (e) { /* σε χρήση */ }
    }
  });
  var sh = ss.insertSheet(prefix + now);
  try {
    var widths = [], left = width;
    for (var c = 1; left > 0; c++) { var w = Math.min(swimColumnWidth_(c), left); widths.push(w); left -= w; }
    if (sh.getMaxColumns() < widths.length) sh.insertColumnsAfter(sh.getMaxColumns(), widths.length - sh.getMaxColumns());
    widths.forEach(function (w2, i) { sh.setColumnWidth(i + 1, w2); });
    var est = swimPdfEstimatedHeight_(width);
    var maxRows = Math.ceil(est * 1.25 / SWIM_ROW_H) + 2;
    if (sh.getMaxRows() < maxRows) sh.insertRowsAfter(sh.getMaxRows(), maxRows - sh.getMaxRows());
    swimForceRowHeights_(sh, 1, maxRows, SWIM_ROW_H);
    sh.getRange(1, 1).setValue('·');
    // Μία σελίδα για n γραμμές των 21 px και (αν extra > 0) μία ακόμη γραμμή extra px;
    var onePage = function (n, extra) {
      var last = extra > 0 ? n + 1 : n;
      if (extra > 0) swimForceRowHeights_(sh, last, 1, extra);
      var mark = sh.getRange(last, widths.length);
      mark.setValue('·');
      SpreadsheetApp.flush();
      var pages = swimPdfPageCount_(swimPdfFetch_(swimPdfUrl_(ss, sh, { rows: last, cols: widths.length })));
      mark.clearContent();
      if (extra > 0) swimForceRowHeights_(sh, last, 1, SWIM_ROW_H);
      if (!(pages > 0)) throw new Error('δεν διαβάστηκε το πλήθος των σελίδων του PDF');
      return pages === 1;
    };
    var lo = Math.floor(est * 0.85 / SWIM_ROW_H), hi = Math.ceil(est * 1.2 / SWIM_ROW_H);
    if (!onePage(lo, 0) || onePage(hi, 0)) return null;
    while (hi - lo > 1) {
      var mid = Math.floor((lo + hi) / 2);
      if (onePage(mid, 0)) lo = mid; else hi = mid;
    }
    var a = 0, b = SWIM_ROW_H;
    while (b - a > 1) {
      var m = Math.floor((a + b) / 2);
      if (onePage(lo, m)) a = m; else b = m;
    }
    return lo * SWIM_ROW_H + a;
  } finally {
    ss.deleteSheet(sh);
  }
}

// ---------------------------------------------------------------------------------------------
// PDF: η πρώτη σελίδα «Με μια ματιά» (2.8.0)
//
// Πριν από την πλήρη αναφορά (ίδια όπως πριν), μία σελίδα για μια γρήγορη ματιά: ο χρόνος και οι συγκρίσεις, οι κύριοι
// δείκτες, τα βασικά σημεία του αγώνα σε προτάσεις, οι χρόνοι ανά τμήμα / 50 / 100 με μπάρες ταχύτητας, η εκκίνηση, οι
// στροφές, ο τερματισμός και το καρέ του τερματισμού. Φτιάχνεται μόνο για το PDF, σε αντίγραφο του φύλλου του αγώνα: γραμμές
// στην αρχή του με ύψος μία σελίδα του PDF (λίγο λιγότερο), ώστε η πλήρης αναφορά να αρχίζει στη 2η σελίδα με τις ίδιες
// αλλαγές σελίδας. Το αντίγραφο σβήνεται μετά την εξαγωγή· το φύλλο του αγώνα δεν αλλάζει.
// ---------------------------------------------------------------------------------------------

/** px που μένουν κάτω στην πρώτη σελίδα: η πρώτη γραμμή της αναφοράς (48 px) δεν χωρά εκεί και αρχίζει στη 2η σελίδα. */
var SWIM_QUICK_SLACK = 4;
/** Τα αντίγραφα του φύλλου για το PDF (σβήνονται· όσα έμειναν από διακοπή, μετά από 10 λεπτά). */
var SWIM_QUICK_PREFIX = '_swim_pdf_';
var SWIM_QUICK_COLORS = {
  good: '#1E8E5A', bad: '#C62828', neutral: '#14243A', goodBg: '#E5F5EC', badBg: '#FCEBEB', bar: '#2E86DE', soft: '#F6F8FB'
};

function swimQuickNum_(v) {
  return typeof v === 'number' && isFinite(v) ? v : null;
}

/** "+0.45" / "-0.30" (αθλητής − σύγκριση: αρνητικό = πιο γρήγορα). */
function swimQuickDelta_(v) {
  if (v === null || v === undefined || !isFinite(v)) return '';
  var a = Math.round(Math.abs(v) * 100) / 100;
  return (a < 0.005 ? '±' : (v > 0 ? '+' : '-')) + a.toFixed(2);
}

function swimQuickFixed_(v, n) {
  return v === null || v === undefined || !isFinite(v) ? '' : (Math.round(v * Math.pow(10, n)) / Math.pow(10, n)).toFixed(n);
}

/** Οι χρόνοι μιας ανάλυσης ανά απόσταση. */
function swimQuickTimes_(analysis) {
  var m = {};
  (analysis && analysis.rows ? analysis.rows : []).forEach(function (r) {
    if (r.t !== null && r.t !== undefined && isFinite(r.t)) m[r.d] = r.t;
  });
  return m;
}

/**
 * Τα τμήματα του πίνακα: κάθε σημείο ελέγχου έως τα 100, ανά 50 έως τα 400, ανά 100 πιο πάνω (mode 'cp' | '50' | '100').
 * { label, d, cum, split, vel, strokes, sr, dps, dak, dPb, dRef, phase }.
 */
function swimQuickSegments_(race, analysis, pbT, refT, mode) {
  var k = race.k || 1, U = race.poolUnit === 'yd' ? 'yd' : '';
  var delta = function (map, d, t) { return t !== null && map[d] !== undefined ? t - map[d] : null; };
  var out = [];
  if (mode === 'cp') {
    analysis.rows.forEach(function (r) {
      if (r.t === null || r.t === undefined) return;
      out.push({ label: r.prevD + '–' + r.d + U, d: r.d, cum: r.t, split: swimQuickNum_(r.segTime), vel: swimQuickNum_(r.vel), strokes: swimQuickNum_(r.strokes),
        sr: swimQuickNum_(r.sr), dps: swimQuickNum_(r.dps), dak: null, dPb: delta(pbT, r.d, r.t), dRef: delta(refT, r.d, r.t), phase: !r.isFree });
    });
    return out;
  }
  var own = swimQuickTimes_(analysis);
  var blocks = analysis.blocks || [];
  var step = mode === '100' ? 100 : 50;
  for (var b = 0; b + step <= race.distance + 1e-9; b += step) {
    var e = b + step;
    var inside = blocks.filter(function (x) { return x.from >= b - 1e-9 && x.to <= e + 1e-9; });
    if (!inside.length) continue;
    var cum = own[e] !== undefined ? own[e] : null;
    var start = b === 0 ? 0 : (own[b] !== undefined ? own[b] : null);
    var split = cum !== null && start !== null ? cum - start : null;
    var avg = function (key) {
      var v = inside.map(function (x) { return x[key]; }).filter(function (x) { return x !== null && x !== undefined && isFinite(x); });
      return v.length ? v.reduce(function (a, c) { return a + c; }, 0) / v.length : null;
    };
    var strokes = inside.some(function (x) { return x.strokes !== null && x.strokes !== undefined; })
      ? inside.reduce(function (a, x) { return a + (x.strokes || 0); }, 0) : null;
    out.push({ label: b + '–' + e + U, d: e, cum: cum, split: split, vel: split ? step * k / split : null, strokes: strokes,
      sr: avg('sr'), dps: avg('dps'), dak: avg('dak'), dPb: delta(pbT, e, cum), dRef: delta(refT, e, cum), phase: false });
  }
  return out;
}

/**
 * Τα δεδομένα της πρώτης σελίδας (καθαρή συνάρτηση, για τα tests): ο χρόνος, οι συγκρίσεις, οι δείκτες, τα βασικά σημεία,
 * τα τμήματα του πίνακα, η εκκίνηση, οι στροφές και ο τερματισμός. kpi: οι τιμές του φύλλου (μετρούν και όσα γράφτηκαν με το χέρι).
 */
function swimQuickLookData_(race, analysis, extras, kpi, mode) {
  var x = extras || {}, s = analysis.summary || {}, k = kpi || {}, n = swimQuickNum_;
  var U = swimUnitLabel_(race);
  var ft = n(k.finalTime) !== null ? k.finalTime : n(s.finalTime);
  var own = swimQuickTimes_(analysis);
  var pbA = x.pb ? x.pb.analysis : null, refA = x.elite ? x.elite.analysis : null;
  var pbT = swimQuickTimes_(pbA), refT = swimQuickTimes_(refA);
  var d = { U: U, ft: ft, dq: !!race.dq };
  d.avgVel = n(k.avgVel) !== null ? k.avgVel : (ft ? race.distance * (race.k || 1) / ft : null);
  d.strokes = n(k.totalStrokes) !== null ? k.totalStrokes : n(s.totalStrokes);
  d.sr = n(k.sr) !== null ? k.sr : n(s.avgSr);
  d.dps = n(k.dps) !== null ? k.dps : n(s.avgDps);
  d.dak = n(k.dak) !== null ? k.dak : n(s.avgDak);
  // 2.9.5: ο ΔΑΚ κάθε 50άρι [{ k, v }] (του φύλλου, αλλιώς της ανάλυσης).
  d.dak50 = !SWIM_DAK50 ? [] : (Array.isArray(k.dak50) ? k.dak50
    : (analysis.blocks || []).map(function (b) { return { k: Math.round(b.to / 50), v: n(b.dak) }; }));

  var compare = function (c, a) {
    if (!c || !a) return null;
    var t = n(a.summary ? a.summary.finalTime : null);
    return { time: t, delta: t !== null && ft !== null ? ft - t : null, label: swimRaceLabel_(c.race, null, true), name: String(c.label || '') };
  };
  d.pb = compare(x.pb, pbA);
  d.ref = compare(x.elite, refA);
  if (d.ref) d.ref.label = d.ref.name;

  var half = race.distance / 2;
  if (race.distance >= 100 && ft !== null && own[half] !== undefined) d.halves = { first: own[half], second: ft - own[half], at: half };

  var st = analysis.start || {}, m = race.manual || {};
  d.reaction = n(m.reaction);
  d.t15 = n(st.t15);
  d.ref15 = refT[15] !== undefined ? refT[15] : null;
  d.breakout = n(st.breakout);
  d.breakoutDist = n(m.breakoutDist);
  d.kicks = n(st.kicks);
  // 2.15.0: ο χρόνος στροφής που έγραψε ο αναλυτής πριν από τον αυτόματο (όπως στο φύλλο και στη σύντομη ανάλυση).
  d.turns = (analysis.turns || []).filter(function (t) { return !t.exchange; }).map(function (t) {
    return { wall: t.wall, inOut: n(t.inOut), turnTime: swimManualTurn_(race, t.wall, 'turnTime', n(t.turnTime)), out15: n(t.out15), underwater: n(t.underwaterTime) };
  });
  var inOuts = d.turns.filter(function (t) { return t.inOut !== null; });
  d.turnAvg = inOuts.length ? inOuts.reduce(function (a, t) { return a + t.inOut; }, 0) / inOuts.length : null;
  d.turnBest = inOuts.length ? inOuts.reduce(function (a, t) { return a === null || t.inOut < a.inOut ? t : a; }, null) : null;
  var refInOuts = refA ? (refA.turns || []).filter(function (t) { return !t.exchange && n(t.inOut) !== null; }) : [];
  d.refTurnAvg = refInOuts.length ? refInOuts.reduce(function (a, t) { return a + t.inOut; }, 0) / refInOuts.length : null;
  // 2.15.0: η διαφορά από την αναφορά στους ίδιους τοίχους (οι μέσοι όροι σε άλλους τοίχους δεν συγκρίνονται).
  var refAt = {};
  refInOuts.forEach(function (t) { refAt[t.wall] = n(t.inOut); });
  var paired = inOuts.filter(function (t) { return refAt[t.wall] !== undefined && refAt[t.wall] !== null; });
  d.refTurnDelta = paired.length ? paired.reduce(function (a, t) { return a + t.inOut - refAt[t.wall]; }, 0) / paired.length : null;
  var fin = analysis.finish || {};
  d.last5 = n(fin.last5);
  d.last15 = n(fin.last15);
  d.lastStroke = n(fin.lastStrokeGap);
  d.warnings = (analysis.warnings || []).length;

  d.mode = mode || (race.distance <= 100 ? 'cp' : (race.distance <= 400 ? '50' : '100'));
  d.segments = swimQuickSegments_(race, analysis, pbT, refT, d.mode);
  d.blocks = (analysis.blocks || []).map(function (b) { return { from: b.from, to: b.to, time: n(b.time), sr: n(b.sr), vel: n(b.vel), style: b.style }; });
  d.refBlocks = refA ? (refA.blocks || []).map(function (b) { return { from: b.from, to: b.to, time: n(b.time) }; }) : [];
  d.cleanVels = analysis.rows.filter(function (r) { return r.isFree && n(r.vel) !== null; }).map(function (r) { return { d: r.d, from: r.prevD, vel: r.vel, style: swimStyleAt_(race, r.d) }; });
  d.im = race.style === 'im' && !race.relay;
  d.points = swimQuickPoints_(race, d);
  return d;
}

/**
 * Τα βασικά σημεία του αγώνα σε σύντομες προτάσεις: { tag, text, tone ('good' | 'bad' | 'neutral') }, με τη σειρά σημασίας
 * (PB, αναφορά, ρυθμός, εκκίνηση, στροφές, χεριές, ταχύτητα, τερματισμός, έλεγχοι).
 */
function swimQuickPoints_(race, d) {
  var out = [], U = d.U, T = swimFormatTime_;
  var add = function (tag, text, tone) { if (text) out.push({ tag: tag, text: text, tone: tone || 'neutral' }); };

  if (d.pb && d.pb.delta !== null && !d.dq) {
    if (d.pb.delta < -0.005) add(swimT_('PB'), swimTF_('Νέο ατομικό ρεκόρ: {0} από τον καλύτερο χρόνο του αθλητή ({1}, {2}).', swimQuickDelta_(d.pb.delta), T(d.pb.time), d.pb.label), 'good');
    else add(swimT_('PB'), swimTF_('{0} από τον καλύτερο χρόνο του αθλητή ({1}, {2}).', swimQuickDelta_(d.pb.delta), T(d.pb.time), d.pb.label), d.pb.delta > 0.005 ? 'bad' : 'neutral');
  }

  if (d.ref && d.ref.delta !== null) {
    // Το 50 με τη μεγαλύτερη διαφορά από την αναφορά.
    var worst = null;
    d.blocks.forEach(function (b) {
      var r = d.refBlocks.filter(function (x) { return x.from === b.from && x.to === b.to; })[0];
      if (!r || b.time === null || r.time === null) return;
      var diff = b.time - r.time;
      if (worst === null || Math.abs(diff) > Math.abs(worst.diff)) worst = { from: b.from, to: b.to, diff: diff };
    });
    var where = worst && d.blocks.length > 1 ? swimTF_(' · η μεγαλύτερη διαφορά στο {0}–{1}{2} ({3})', worst.from, worst.to, U, swimQuickDelta_(worst.diff)) : '';
    add(swimT_('ΑΝΑΦΟΡΑ'), swimTF_('{0} από την αναφορά {1} ({2}){3}.', swimQuickDelta_(d.ref.delta), d.ref.name, T(d.ref.time), where),
      d.ref.delta < -0.005 ? 'good' : 'neutral');
  }

  if (d.halves) {
    var diff = d.halves.second - d.halves.first;
    var text = swimTF_('1ο μισό {0} · 2ο μισό {1} ({2}).', T(d.halves.first), T(d.halves.second), swimQuickDelta_(diff));
    // Ανά 50 μετά το πρώτο (χωρίς την εκκίνηση): το πιο γρήγορο και το πιο αργό.
    var later = d.blocks.filter(function (b) { return b.from > 0 && b.time !== null; });
    if (later.length >= 2) {
      var fast = later.reduce(function (a, b) { return b.time < a.time ? b : a; });
      var slow = later.reduce(function (a, b) { return b.time > a.time ? b : a; });
      text += swimTF_(' Μετά το 1ο 50: πιο γρήγορο το {0}–{1} ({2}), πιο αργό το {3}–{4} ({5}).', fast.from, fast.to, T(fast.time), slow.from, slow.to, T(slow.time));
    }
    add(swimT_('ΡΥΘΜΟΣ'), text, 'neutral');
  }

  if (d.t15 !== null || d.reaction !== null) {
    var parts = [];
    if (d.t15 !== null) parts.push(swimMark15Text_(race, swimTF_('15{0} σε {1}', U, T(d.t15))) + (d.ref15 !== null ? swimTF_(' ({0} από την αναφορά)', swimQuickDelta_(d.t15 - d.ref15)) : ''));
    if (d.reaction !== null) parts.push(swimTF_('αντίδραση {0}', swimQuickFixed_(d.reaction, 2)));
    if (d.breakoutDist !== null) parts.push(swimTF_('έξοδος από το νερό στα {0}{1}', swimQuickFixed_(d.breakoutDist, 1), U));
    if (d.kicks !== null && d.kicks > 0) parts.push(swimTF_('{0} υποβρύχιοι δελφινισμοί', d.kicks));
    var startText = parts.join(' · ');
    add(swimT_('ΕΚΚΙΝΗΣΗ'), startText.charAt(0).toUpperCase() + startText.substring(1) + '.',
      d.ref15 !== null && d.t15 !== null ? (d.t15 - d.ref15 <= 0 ? 'good' : 'neutral') : 'neutral');
  }

  if (d.turnAvg !== null) {
    var turnText = d.turns.filter(function (t) { return t.inOut !== null; }).length > 1
      ? swimMark15Text_(race, swimTF_('Στροφές (-5/+15): μέσος όρος {0} · η πιο γρήγορη στα {1}{2} ({3})', swimQuickFixed_(d.turnAvg, 2), d.turnBest.wall, U, swimQuickFixed_(d.turnBest.inOut, 2)))
      : swimMark15Text_(race, swimTF_('Στροφή (-5/+15) στα {0}{1}: {2}', d.turnBest.wall, U, swimQuickFixed_(d.turnAvg, 2)));
    if (d.refTurnDelta !== null) turnText += swimTF_(' ({0} από την αναφορά)', swimQuickDelta_(d.refTurnDelta));
    add(swimT_('ΣΤΡΟΦΕΣ'), turnText + '.', d.refTurnDelta !== null && d.refTurnDelta <= 0 ? 'good' : 'neutral');
  }

  if (d.sr !== null || d.dps !== null) {
    var strokeText = [d.sr !== null ? swimTF_('Συχνότητα {0} κύκλοι/λεπτό', swimQuickFixed_(d.sr, 1)) : '',
      d.dps !== null ? swimTF_('μήκος χεριάς {0} m', swimQuickFixed_(d.dps, 2)) : ''].filter(function (t) { return t; }).join(' · ');
    var withSr = d.blocks.filter(function (b) { return b.sr !== null; });
    // 2.15.0: στη μικτή μόνο τα 50άρια του στυλ του τέλους (η συχνότητα δεν συγκρίνεται από στυλ σε στυλ).
    if (d.im && withSr.length) {
      var lastStyle = withSr[withSr.length - 1].style;
      withSr = withSr.filter(function (b) { return b.style === lastStyle; });
    }
    if (withSr.length >= 2) {
      var change = withSr[withSr.length - 1].sr - withSr[0].sr;
      if (Math.abs(change) >= 1) strokeText += swimTF_(' · στο τελευταίο 50 η συχνότητα {0} κατά {1}', change > 0 ? swimT_('ανέβηκε') : swimT_('έπεσε'), swimQuickFixed_(Math.abs(change), 1));
    }
    add(swimT_('ΧΕΡΙΕΣ'), strokeText.charAt(0).toUpperCase() + strokeText.substring(1) + '.', 'neutral');
  }

  var vels = d.cleanVels;
  if (d.im && vels.length) {
    var endStyle = vels[vels.length - 1].style;
    vels = vels.filter(function (x) { return x.style === endStyle; });
  }
  if (vels.length >= 2) {
    var best = vels.reduce(function (a, b) { return b.vel > a.vel ? b : a; });
    var lastV = vels[vels.length - 1];
    var drop = best.vel > 0 ? (best.vel - lastV.vel) / best.vel : 0;
    if (drop >= 0.03 && lastV !== best)
      add(swimT_('ΤΑΧΥΤΗΤΑ'), swimTF_('Η ταχύτητα της καθαρής κολύμβησης έπεσε {0}% από το καλύτερο τμήμα ({1}–{2}{3}: {4} m/s) στο τελευταίο ({5}–{6}{3}: {7} m/s).',
        Math.round(drop * 100), best.from, best.d, U, swimQuickFixed_(best.vel, 2), lastV.from, lastV.d, swimQuickFixed_(lastV.vel, 2)), drop >= 0.08 ? 'bad' : 'neutral');
  }

  if (d.last5 !== null) {
    add(swimT_('ΤΕΡΜΑΤΙΣΜΟΣ'), swimTF_('Τελευταία 5{0}: {1}', U, swimQuickFixed_(d.last5, 2)) +
      (d.lastStroke !== null ? swimTF_(' · από την τελευταία χεριά στον τοίχο {0}', swimQuickFixed_(d.lastStroke, 2)) : '') + '.', 'neutral');
  }

  if (d.warnings > 0) add(swimT_('ΕΛΕΓΧΟΣ'), swimTF_('{0} προειδοποιήσεις στα δεδομένα: δες την πλήρη αναφορά.', d.warnings), 'bad');
  return out;
}

/** Οι στήλες c1..c2 ενωμένες, με την ίδια μορφή σε όλες (φόντο). */
function swimQuickSet_(g, r, c1, c2, v, fmt) {
  g.set(r, c1, v, fmt);
  for (var c = c1 + 1; c <= c2; c++) g.set(r, c, '', { bg: fmt && fmt.bg ? fmt.bg : undefined });
  if (c2 > c1) g.merge(r, c1, r, c2);
}

/** Πλάτος (px) των στηλών c1..c2. */
function swimQuickWidth_(c1, c2) {
  var w = 0;
  for (var c = c1; c <= c2; c++) w += swimColumnWidth_(c);
  return w;
}

/**
 * Η πρώτη σελίδα σε γραμμές με ακριβές ύψος (px): { grid, heights: [ύψος της γραμμής 1, 2, …], cols, images, total, level }.
 * page: { height (px της σελίδας του PDF), cols (οι στήλες της αναφοράς) }. Αν το περιεχόμενο δεν χωρά, λιγότερα: σημεία,
 * μικρότερη εικόνα, τμήματα ανά 50 / 100, χωρίς τη λωρίδα εκκίνησης-στροφών-τερματισμού.
 */
function swimBuildQuickLook_(race, analysis, extras, kpi, page) {
  var H = page && page.height > 0 ? page.height : 0, W = page && page.cols > 0 ? page.cols : 15;
  if (!(H > 200) || W < 12) return null;
  var budget = H - SWIM_QUICK_SLACK;
  var modes = race.distance <= 100 ? ['cp', '50', null] : (race.distance <= 400 ? ['50', '100', null] : ['100', null]);
  var levels = [
    { points: 7, image: 300, mode: modes[0], strip: true },
    { points: 5, image: 230, mode: modes[0], strip: true },
    { points: 5, image: 230, mode: modes[1] || modes[0], strip: true },
    { points: 4, image: 200, mode: modes[1] || modes[0], strip: false },
    { points: 3, image: 0, mode: modes[1] || modes[0], strip: false },
    { points: 3, image: 0, mode: null, strip: false }
  ];
  for (var i = 0; i < levels.length; i++) {
    var q = swimQuickLayout_(race, analysis, extras, kpi, W, levels[i], 0);
    if (q.total <= budget) {
      // Το υπόλοιπο της σελίδας κενό πριν από την τελευταία γραμμή (στο κάτω μέρος της σελίδας): η αναφορά αρχίζει στην επόμενη.
      var rest = Math.floor(budget - q.total);
      if (rest >= 1) q = swimQuickLayout_(race, analysis, extras, kpi, W, levels[i], rest);
      q.level = i;
      return q;
    }
  }
  return null;
}

function swimQuickLayout_(race, analysis, extras, kpi, W, level, spacer) {
  var g = new SwimGrid_(), heights = [], images = [], C = SWIM_COLORS, Q = SWIM_QUICK_COLORS;
  var d = swimQuickLookData_(race, analysis, extras, kpi, level.mode || undefined);
  var r = 0;
  var row = function (h) { r++; heights.push(h); return r; };
  var blank = function (h, bg) { var x = row(h); if (bg) for (var c = 1; c <= W; c++) g.set(x, c, '', { bg: bg }); return x; };
  var T = swimFormatTime_;
  var hv = swimHeaderValues_(race);

  // ---- Τίτλος (όπως της αναφοράς).
  var r1 = row(48);
  swimQuickSet_(g, r1, 1, 9, 'SWIMMING RACE ANALYSIS', { bold: true, size: 18, color: C.titleText, bg: C.title });
  swimQuickSet_(g, r1, 10, W, swimT_('ΜΕ ΜΙΑ ΜΑΤΙΑ'), { bold: true, size: 13, color: C.accent, bg: C.title, align: 'right' });
  var r2 = row(26);
  swimQuickSet_(g, r2, 1, 9, swimT_('Κ.Ο.Ε. · Ανάλυση αγώνα με Kinovea'), { size: 9, color: C.subText, bg: C.title });
  swimQuickSet_(g, r2, 10, W, swimT_('Η πλήρης ανάλυση ακολουθεί στις επόμενες σελίδες'), { size: 9, color: C.subText, bg: C.title, align: 'right' });
  blank(5, C.accent);
  blank(10);

  // ---- Αθλητής και αγώνας.
  var r5 = row(38);
  swimQuickSet_(g, r5, 1, 8, hv.athlete || swimT_('Αγώνας'), { bold: true, size: 18, color: C.title, fmt: '@' });
  swimQuickSet_(g, r5, 9, W, hv.eventLine, { bold: true, size: 13, color: C.title, align: 'right', fmt: '@' });
  var r6 = row(24);
  swimQuickSet_(g, r6, 1, 8, hv.clubLine, { size: 10, color: C.dim, fmt: '@' });
  swimQuickSet_(g, r6, 9, W, hv.compLine, { size: 10, color: C.dim, align: 'right', fmt: '@' });
  blank(14);

  // ---- Ο χρόνος και οι συγκρίσεις.
  var tone = function (delta) { return delta === null ? C.title : (delta < -0.005 ? Q.good : (delta > 0.005 ? Q.bad : C.title)); };
  var heroes = [
    { c1: 1, c2: 4, cap: swimT_('ΤΕΛΙΚΟΣ ΧΡΟΝΟΣ'), val: d.dq ? 'DQ' : (d.ft !== null ? T(d.ft) : '–'),
      sub: d.avgVel !== null ? swimTF_('μέση ταχύτητα {0} m/s', swimQuickFixed_(d.avgVel, 2)) : '', color: C.title, bg: C.kpi },
    { c1: 5, c2: 8, cap: swimT_('ΣΕ ΣΧΕΣΗ ΜΕ ΤΟ PB'), val: d.pb && d.pb.delta !== null ? swimQuickDelta_(d.pb.delta) : '–',
      sub: d.pb ? d.pb.label + (d.pb.time !== null ? ' · ' + T(d.pb.time) : '') : swimT_('χωρίς προηγούμενο αγώνα'), color: tone(d.pb ? d.pb.delta : null), bg: C.kpi },
    { c1: 9, c2: 12, cap: swimT_('ΣΕ ΣΧΕΣΗ ΜΕ ΤΗΝ ΑΝΑΦΟΡΑ'), val: d.ref && d.ref.delta !== null ? swimQuickDelta_(d.ref.delta) : '–',
      sub: d.ref ? d.ref.name + (d.ref.time !== null ? ' · ' + T(d.ref.time) : '') : swimT_('χωρίς αναφορά'), color: tone(d.ref ? d.ref.delta : null), bg: C.kpi },
    d.halves
      ? { c1: 13, c2: W, cap: swimTF_('1Ο / 2Ο ΜΙΣΟ ({0}{1})', d.halves.at, d.U), val: T(d.halves.first) + ' / ' + T(d.halves.second),
        sub: swimTF_('διαφορά {0}', swimQuickDelta_(d.halves.second - d.halves.first)), color: C.title, bg: C.kpi, small: true }
      : { c1: 13, c2: W, cap: swimT_('ΧΕΡΙΕΣ'), val: d.strokes !== null ? swimQuickFixed_(d.strokes, d.strokes % 1 ? 1 : 0) : '–',
        sub: swimT_('σύνολο του αγώνα'), color: C.title, bg: C.kpi }
  ];
  var h1 = row(22), h2 = row(54), h3 = row(36);
  heroes.forEach(function (h, i) {
    var bg = i === 0 ? '#E8F1FB' : h.bg;
    swimQuickSet_(g, h1, h.c1, h.c2, h.cap, { bold: true, size: 8, color: C.dim, bg: bg, align: 'center' });
    swimQuickSet_(g, h2, h.c1, h.c2, h.val, { bold: true, size: h.small ? 17 : (i === 0 ? 30 : 24), color: h.color, bg: bg, align: 'center', fmt: '@' });
    swimQuickSet_(g, h3, h.c1, h.c2, h.sub, { size: 8, color: C.dim, bg: bg, align: 'center', wrap: true, fmt: '@' });
  });
  blank(14);

  // ---- Δείκτες.
  // 2.9.5: κάτω από τον μέσο όρο του ΔΑΚ ο ΔΑΚ κάθε 50άρι, όταν χωράει σε μία γραμμή του πλακιδίου (π.χ. τα δύο 50άρια των 100).
  var dak50 = d.dak50.length >= 2 && d.dak50.some(function (x) { return x.v !== null; }) ? swimDak50Text_(d.dak50) : '';
  if (dak50 && swimTextLines_(dak50, swimQuickWidth_(9, 10) - 5, swimFontSize_(8) * 4 / 3, false) > 1) dak50 = '';
  var tiles = [
    { cap: swimT_('ΑΝΤΙΔΡΑΣΗ'), val: swimQuickFixed_(d.reaction, 2), sub: 'sec' },
    { cap: swimMark15Text_(race, swimTF_('ΕΚΚΙΝΗΣΗ 0-15{0}', d.U.replace('.', '').toUpperCase())), val: d.t15 !== null ? T(d.t15) : '', sub: swimT_('από το σήμα') },
    { cap: swimT_('ΣΥΧΝΟΤΗΤΑ'), val: swimQuickFixed_(d.sr, 1), sub: swimT_('κύκλοι/λεπτό') },
    { cap: swimT_('ΜΗΚΟΣ ΧΕΡΙΑΣ'), val: swimQuickFixed_(d.dps, 2), sub: swimT_('m/χεριά') },
    { cap: swimT_(dak50 ? 'ΔΑΚ (μ.ο.)' : 'ΔΑΚ'), val: swimQuickFixed_(d.dak, 2), sub: dak50 || swimT_('μ.ο. 50άρι'), accent: true },
    { cap: swimMark15Text_(race, swimT_('ΣΤΡΟΦΕΣ -5/+15')), val: swimQuickFixed_(d.turnAvg, 2), sub: swimT_('μέσος όρος (sec)') },
    { cap: swimTF_('ΤΕΛΕΥΤΑΙΑ 5{0}', d.U.replace('.', '').toUpperCase()), val: swimQuickFixed_(d.last5, 2), sub: 'sec' }
  ];
  var k1 = row(20), k2 = row(38), k3 = row(22);
  tiles.forEach(function (t, i) {
    var c1 = 1 + 2 * i, c2 = i === tiles.length - 1 ? W : c1 + 1;
    var bg = t.accent ? C.kpiDak : C.kpi;
    swimQuickSet_(g, k1, c1, c2, t.cap, { bold: true, size: 8, color: C.dim, bg: bg, align: 'center' });
    swimQuickSet_(g, k2, c1, c2, t.val || '–', { bold: true, size: 18, color: t.accent ? C.dakText : C.title, bg: bg, align: 'center', fmt: '@' });
    swimQuickSet_(g, k3, c1, c2, t.sub, { size: 8, color: C.dim, bg: bg, align: 'center', fmt: '@' });
  });
  blank(16);

  // ---- Βασικά σημεία (αριστερά) και το καρέ του τερματισμού (δεξιά).
  var frame = race.finalFrame && race.finalFrame.fileId && level.image > 0 ? race.finalFrame.fileId : '';
  var textEnd = frame ? 8 : W;
  var sec = row(28);
  swimQuickSet_(g, sec, 1, textEnd, swimT_('Βασικά σημεία'), { bg: C.section, color: C.sectionText, bold: true, size: 11 });
  if (frame) swimQuickSet_(g, sec, textEnd + 1, W, swimT_('Ο τερματισμός'), { bg: C.section, color: C.sectionText, bold: true, size: 11 });
  var points = d.points.slice(0, level.points);
  var pointsTop = r + 1, used = 0;
  var textWidth = swimQuickWidth_(2, textEnd);
  points.forEach(function (p) {
    var h = Math.max(34, swimTextHeight_(p.text, textWidth, 10, false) + 8);
    var x = row(h);
    used += h;
    var bg = p.tone === 'good' ? Q.good : (p.tone === 'bad' ? Q.bad : Q.neutral);
    g.set(x, 1, p.tag, { bold: true, size: 8, color: '#FFFFFF', bg: bg, align: 'center', wrap: true, fmt: '@' });
    swimQuickSet_(g, x, 2, textEnd, p.text, { size: 10, color: C.text, wrap: true, fmt: '@', bg: p.tone === 'good' ? Q.goodBg : (p.tone === 'bad' ? Q.badBg : Q.soft) });
  });
  if (!points.length) {
    var none = row(30);
    used += 30;
    swimQuickSet_(g, none, 1, textEnd, swimT_('Δεν υπάρχουν ακόμη αρκετά δεδομένα για τα βασικά σημεία.'), { size: 10, color: C.dim, fmt: '@' });
  }
  if (frame) {
    var boxW = swimQuickWidth_(textEnd + 1, W) - 12;
    var boxH = Math.min(level.image, Math.round(boxW * 9 / 16));
    if (used < boxH + 8) {
      // Χώρος για την εικόνα κάτω από τα σημεία.
      var extra = boxH + 8 - used;
      while (extra > 0) { var hh = Math.min(30, extra); row(hh); extra -= hh; }
    }
    images.push({ fileId: frame, row: pointsTop, col: textEnd + 1, offsetX: 6, offsetY: 4, width: boxW, height: boxH, fit: true,
      x: swimQuickWidth_(1, textEnd) + 6 });
  }
  blank(16);

  // ---- Χρόνοι ανά τμήμα / 50 / 100 με μπάρες ταχύτητας.
  if (level.mode && d.segments.length) {
    var title = d.mode === 'cp' ? swimT_('Χρόνοι ανά σημείο ελέγχου') : (d.mode === '50' ? swimTF_('Χρόνοι ανά 50{0}', d.U) : swimTF_('Χρόνοι ανά 100{0}', d.U));
    var st = row(28);
    swimQuickSet_(g, st, 1, W, title, { bg: C.section, color: C.sectionText, bold: true, size: 11 });
    var head = row(34);
    var hfmt = { bg: C.header, color: C.headerText, bold: true, wrap: true, align: 'center', size: 8 };
    var cols = [
      [1, 1, swimT_('Τμήμα')], [2, 2, swimT_('Χρόνος')], [3, 3, swimT_('Ενδιάμεσος')], [4, 4, 'm/s'], [5, 8, swimT_('Ταχύτητα')],
      [9, 9, swimT_('Χεριές')], [10, 10, swimT_('Συχνότητα')], [11, 11, swimT_('Μήκος χεριάς')], [12, 12, swimT_('Δ PB')],
      [13, 14, swimT_('Δ αναφοράς')], [15, W, d.mode === 'cp' ? (SWIM_DAK50 ? swimT_('ΔΑΚ 50άρι') : '') : swimT_('ΔΑΚ')]
    ];
    // 2.9.5: ο ΔΑΚ κάθε 50άρι στη γραμμή όπου τελειώνει (ανά σημείο ελέγχου) ή στη γραμμή του (ανά 50), όπως στο φύλλο.
    var dakAt = {};
    d.dak50.forEach(function (x) { dakAt[x.k * 50] = x.v; });
    var dakOf = function (s) {
      if (SWIM_DAK50 && d.mode !== '100' && dakAt[s.d] !== undefined) return dakAt[s.d];
      return d.mode === 'cp' ? null : s.dak;
    };
    cols.forEach(function (c) { swimQuickSet_(g, head, c[0], c[1], c[2], hfmt); });
    // Η κλίμακα των μπαρών από την καθαρή κολύμβηση (η εκκίνηση και οι στροφές, πιο γρήγορες, ως το τέλος της μπάρας).
    var vmax = 0, vmin = Infinity;
    var scaled = d.segments.filter(function (s) { return s.vel !== null && !s.phase; });
    if (scaled.length < 2) scaled = d.segments.filter(function (s) { return s.vel !== null; });
    scaled.forEach(function (s) { vmax = Math.max(vmax, s.vel); vmin = Math.min(vmin, s.vel); });
    var first = r + 1;
    d.segments.forEach(function (s, i) {
      var x = row(d.segments.length > 12 ? 24 : 28);
      var bg = i % 2 ? '#FFFFFF' : Q.soft;
      var cell = function (c1, c2, v, extra) {
        var f = { bg: bg, align: 'center', size: 10, color: C.text, fmt: '@' };
        if (extra) for (var key in extra) if (Object.prototype.hasOwnProperty.call(extra, key)) f[key] = extra[key];
        swimQuickSet_(g, x, c1, c2, v, f);
      };
      cell(1, 1, s.label, { bold: true, color: C.headerText, bg: s.phase ? C.phase : C.label });
      cell(2, 2, s.cum !== null ? T(s.cum) : '', { bold: true });
      cell(3, 3, s.split !== null ? swimQuickFixed_(s.split, 2) : '');
      cell(4, 4, swimQuickFixed_(s.vel, 2), s.phase ? { color: C.dim } : null);
      // Μπάρα ταχύτητας (SPARKLINE): από λίγο κάτω από την πιο αργή ως την πιο γρήγορη, οι συμβατικές (εκκίνηση, στροφή) αχνές.
      var lo = vmin < Infinity ? Math.max(0, vmin - 0.25 * (vmax - vmin) - 0.05) : 0;
      var spark = s.vel !== null && vmax > lo
        ? '=SPARKLINE({' + swimQuickFixed_(Math.max(0, Math.min(vmax, s.vel) - lo), 3) + '},{"charttype","bar";"max",' + swimQuickFixed_(vmax - lo, 3) + ';"color1","' + (s.phase ? '#B0BEC5' : Q.bar) + '"})'
        : '';
      cell(5, 8, spark, { fmt: undefined });
      cell(9, 9, s.strokes !== null ? swimQuickFixed_(s.strokes, s.strokes % 1 ? 1 : 0) : '');
      cell(10, 10, swimQuickFixed_(s.sr, 1));
      cell(11, 11, swimQuickFixed_(s.dps, 2));
      cell(12, 12, swimQuickDelta_(s.dPb), { bold: true, color: tone(s.dPb) });
      cell(13, 14, swimQuickDelta_(s.dRef), { bold: true, color: tone(s.dRef) });
      cell(15, W, swimQuickFixed_(dakOf(s), 2), { color: C.dakText, bold: true });
    });
    g.box(head, 1, r, W);
    blank(16);
  }

  // ---- Εκκίνηση, στροφές, τερματισμός.
  if (level.strip) {
    var panels = [
      { c1: 1, c2: 5, title: swimT_('Εκκίνηση'), lines: [
        [swimT_('Αντίδραση'), swimQuickFixed_(d.reaction, 2)],
        [swimMark15Text_(race, swimTF_('Χρόνος 15{0}', d.U)), d.t15 !== null ? T(d.t15) : ''],
        [swimT_('Έξοδος από το νερό'), [d.breakout !== null ? swimQuickFixed_(d.breakout, 2) + ' s' : '', d.breakoutDist !== null ? swimQuickFixed_(d.breakoutDist, 1) + ' ' + d.U : ''].filter(function (v) { return v; }).join(' · ')],
        [swimT_('Υποβρύχιοι δελφινισμοί'), d.kicks !== null ? String(d.kicks) : '']
      ] },
      { c1: 6, c2: 10, title: swimT_('Στροφές'), lines: swimQuickTurnLines_(d).map(function (l) { return [swimMark15Text_(race, l[0]), l[1]]; }) },
      { c1: 11, c2: W, title: swimT_('Τερματισμός'), lines: [
        [swimTF_('Τελευταία 5{0}', d.U), swimQuickFixed_(d.last5, 2)],
        [swimTF_('Τελευταία 15{0}', d.U), swimQuickFixed_(d.last15, 2)],
        [swimT_('Τελευταία χεριά → τοίχος'), swimQuickFixed_(d.lastStroke, 2)],
        [swimT_('Χεριές του αγώνα'), d.strokes !== null ? swimQuickFixed_(d.strokes, d.strokes % 1 ? 1 : 0) : '']
      ] }
    ];
    var ph = row(28);
    panels.forEach(function (p) { swimQuickSet_(g, ph, p.c1, p.c2, p.title, { bg: C.section, color: C.sectionText, bold: true, size: 11 }); });
    var lines = Math.max.apply(null, panels.map(function (p) { return p.lines.length; }));
    var firstLine = r + 1;
    for (var li = 0; li < lines; li++) {
      var x = row(26);
      panels.forEach(function (p) {
        var line = p.lines[li] || ['', ''];
        var bg = li % 2 ? '#FFFFFF' : Q.soft;
        swimQuickSet_(g, x, p.c1, p.c2 - 2, line[0], { size: 10, color: C.dim, bg: bg, fmt: '@' });
        swimQuickSet_(g, x, p.c2 - 1, p.c2, line[0] ? (line[1] || '–') : '', { size: 10, bold: true, color: C.text, bg: bg, align: 'right', fmt: '@' });
      });
    }
    panels.forEach(function (p) { g.box(firstLine, p.c1, r, p.c2); });
    blank(12);
  }

  // ---- Τέλος της σελίδας.
  if (spacer > 0) blank(spacer);
  var f = row(22);
  swimQuickSet_(g, f, 1, W, swimTF_('Ακολουθεί η πλήρης ανάλυση του αγώνα · Swim Analysis {0}', SWIM_VERSION), { size: 8, color: C.dim, align: 'right', fmt: '@' });

  var total = heights.reduce(function (a, h) { return a + h; }, 0);
  return { grid: g, heights: heights, cols: W, images: images, total: total, data: d };
}

/** Οι γραμμές των στροφών: έως τρεις μία-μία, αλλιώς μέσος όρος, η πιο γρήγορη και η πιο αργή (-5/+15). */
function swimQuickTurnLines_(d) {
  var list = d.turns.filter(function (t) { return t.inOut !== null || t.turnTime !== null; });
  var U = d.U;
  if (!list.length) return [[swimT_('Χωρίς στροφές με χρόνους'), '']];
  if (list.length <= 3) {
    var lines = list.map(function (t) {
      return [swimTF_('Στα {0}{1} (-5/+15)', t.wall, U), [swimQuickFixed_(t.inOut, 2), t.turnTime !== null ? swimTF_('στροφή {0}', swimQuickFixed_(t.turnTime, 2)) : '']
        .filter(function (v) { return v; }).join(' · ')];
    });
    if (d.turnAvg !== null && list.length > 1) lines.push([swimT_('Μέσος όρος -5/+15'), swimQuickFixed_(d.turnAvg, 2)]);
    return lines;
  }
  var timed = list.filter(function (t) { return t.inOut !== null; });
  var slow = timed.length ? timed.reduce(function (a, t) { return t.inOut > a.inOut ? t : a; }) : null;
  return [
    [swimT_('Μέσος όρος -5/+15'), swimQuickFixed_(d.turnAvg, 2)],
    [swimT_('Η πιο γρήγορη'), d.turnBest ? swimTF_('{0} στα {1}{2}', swimQuickFixed_(d.turnBest.inOut, 2), d.turnBest.wall, U) : ''],
    [swimT_('Η πιο αργή'), slow ? swimTF_('{0} στα {1}{2}', swimQuickFixed_(slow.inOut, 2), slow.wall, U) : ''],
    [swimT_('Στροφές με χρόνο'), String(timed.length)]
  ];
}

/** Η πρώτη σελίδα στις γραμμές 1..n ενός φύλλου (μόλις μπήκαν): τιμές, μορφή, ενώσεις, πλαίσια, ύψη, εικόνες. */
function swimRenderQuickLook_(sheet, q) {
  var g = q.grid, n = q.heights.length, W = q.cols;
  var values = [], bgs = [], weights = [], colors = [], sizes = [], aligns = [], wraps = [], byFormat = {};
  for (var r = 1; r <= n; r++) {
    var vr = [], br = [], wr = [], cr = [], zr = [], ar = [], wp = [];
    for (var c = 1; c <= W; c++) {
      var cell = g.get(r, c) || {};
      vr.push(cell.v === undefined || cell.v === null ? '' : cell.v);
      if (cell.fmt) (byFormat[cell.fmt] = byFormat[cell.fmt] || []).push(swimA1_(r, c));
      br.push(cell.bg || '#ffffff');
      wr.push(cell.bold ? 'bold' : 'normal');
      cr.push(cell.color || SWIM_COLORS.text);
      zr.push(swimFontSize_(cell.size));
      ar.push(cell.align || 'left');
      wp.push(!!cell.wrap);
    }
    values.push(vr); bgs.push(br); weights.push(wr); colors.push(cr); sizes.push(zr); aligns.push(ar); wraps.push(wp);
  }
  var range = sheet.getRange(1, 1, n, W);
  range.breakApart();
  range.setBorder(false, false, false, false, false, false);
  Object.keys(byFormat).forEach(function (fmt) { sheet.getRangeList(byFormat[fmt]).setNumberFormat(fmt); });
  range.setFontFamily(SWIM_FONT);
  range.setValues(values);
  range.setBackgrounds(bgs);
  range.setFontWeights(weights);
  range.setFontStyles(values.map(function (vr) { return vr.map(function () { return 'normal'; }); }));
  range.setFontColors(colors);
  range.setFontSizes(sizes);
  range.setHorizontalAlignments(aligns);
  range.setWraps(wraps);
  range.setVerticalAlignment('middle');
  g.merges.forEach(function (m) { sheet.getRange(m[0], m[1], m[2] - m[0] + 1, m[3] - m[1] + 1).merge(); });
  g.boxes.forEach(function (b) {
    sheet.getRange(b[0], b[1], b[2] - b[0] + 1, b[3] - b[1] + 1).setBorder(true, true, true, true, true, true, SWIM_COLORS.border, SpreadsheetApp.BorderStyle.SOLID);
  });
  var from = 1;
  for (var i = 2; i <= n + 1; i++) {
    if (i <= n && q.heights[i - 1] === q.heights[from - 1]) continue;
    swimForceRowHeights_(sheet, from, i - from, q.heights[from - 1]);
    from = i;
  }
  (q.images || []).forEach(function (img) {
    try {
      var blob = DriveApp.getFileById(img.fileId).getBlob();
      var im = sheet.insertImage(blob, img.col, img.row, img.offsetX, img.offsetY);
      var w = img.width, h = img.height;
      var w0 = swimImageSize_(im, 'Width'), h0 = swimImageSize_(im, 'Height');
      if (img.fit && w0 > 0 && h0 > 0) {
        var s = Math.min(img.width / w0, img.height / h0);
        w = Math.max(1, Math.round(w0 * s));
        h = Math.max(1, Math.round(h0 * s));
        var at = swimColumnAt_(img.x + Math.round((img.width - w) / 2));
        im.setAnchorCell(sheet.getRange(img.row, at.col)).setAnchorCellXOffset(at.offset);
      }
      im.setWidth(w).setHeight(h);
    } catch (e) { /* η σελίδα χωρίς την εικόνα */ }
  });
}

/**
 * Αντίγραφο του φύλλου του αγώνα με την πρώτη σελίδα στην αρχή (γραμμές με ύψος μία σελίδα): οι εικόνες και τα γραφήματα
 * της αναφοράς κατεβαίνουν μαζί με τις γραμμές τους. Επιστρέφει { sheet, rows }.
 */
function swimQuickLookSheet_(ss, sheet, q) {
  var now = Date.now();
  ss.getSheets().forEach(function (s) {
    // Μόνο τα αντίγραφα που ξέμειναν (όνομα: το πρόθεμα και η ώρα τους), όχι άλλα φύλλα με όμοιο όνομα.
    var name = s.getName(), stamp = name.substring(SWIM_QUICK_PREFIX.length);
    if (name.indexOf(SWIM_QUICK_PREFIX) === 0 && /^\d+$/.test(stamp) && now - Number(stamp) > 10 * 60 * 1000) {
      try { ss.deleteSheet(s); } catch (e) { /* σε χρήση */ }
    }
  });
  var count = function (sh) {
    var c = { images: 0, charts: 0 };
    try { c.images = sh.getImages().length; } catch (e) { /* παλιότερο Apps Script */ }
    try { c.charts = sh.getCharts().length; } catch (e2) { /* τίποτα */ }
    return c;
  };
  var source = count(sheet);
  var copy = sheet.copyTo(ss);
  try {
    copy.setName(SWIM_QUICK_PREFIX + now);
    // Το αντίγραφο πρέπει να έχει όλες τις εικόνες και τα γραφήματα της αναφοράς· αλλιώς το PDF γίνεται όπως πριν.
    var copied = count(copy);
    if (copied.images !== source.images || copied.charts !== source.charts) throw new Error('copy without the images of the report');
    var n = q.heights.length;
    var images = [], charts = [];
    try { images = copy.getImages().map(function (im) { var a = im.getAnchorCell(); return { row: a.getRow(), col: a.getColumn() }; }); } catch (e) { images = []; }
    try { charts = copy.getCharts().map(function (ch) { var i = ch.getContainerInfo(); return { row: i.getAnchorRow(), col: i.getAnchorColumn(), x: i.getOffsetX(), y: i.getOffsetY() }; }); } catch (e2) { charts = []; }
    copy.insertRowsBefore(1, n);
    // Όσα δεν κατέβηκαν μόνα τους με τις γραμμές τους κατεβαίνουν εδώ (ξανά από το φύλλο, με την ίδια σειρά).
    try {
      var nowImages = copy.getImages();
      if (nowImages.length === images.length) nowImages.forEach(function (im, i) {
        var a = im.getAnchorCell();
        if (a.getRow() === images[i].row && a.getColumn() === images[i].col) im.setAnchorCell(copy.getRange(images[i].row + n, images[i].col));
      });
    } catch (e3) { /* όπως είναι */ }
    try {
      var nowCharts = copy.getCharts();
      if (nowCharts.length === charts.length) nowCharts.forEach(function (ch, i) {
        var info = ch.getContainerInfo(), x = charts[i];
        if (info.getAnchorRow() === x.row && info.getAnchorColumn() === x.col)
          copy.updateChart(ch.modify().setPosition(x.row + n, x.col, x.x, x.y).build());
      });
    } catch (e4) { /* όπως είναι */ }
    // Όλα στη θέση τους, μία σελίδα πιο κάτω· αλλιώς το PDF όπως πριν.
    var moved = copy.getImages().map(function (im) { return im.getAnchorCell().getRow(); }).sort(function (a, b) { return a - b; });
    var want = images.map(function (x) { return x.row + n; }).sort(function (a, b) { return a - b; });
    if (JSON.stringify(moved) !== JSON.stringify(want)) throw new Error('the images of the report did not move');
    var movedCharts = copy.getCharts().map(function (ch) { return ch.getContainerInfo().getAnchorRow(); }).sort(function (a, b) { return a - b; });
    var wantCharts = charts.map(function (x) { return x.row + n; }).sort(function (a, b) { return a - b; });
    if (JSON.stringify(movedCharts) !== JSON.stringify(wantCharts)) throw new Error('the charts of the report did not move');
    swimRenderQuickLook_(copy, q);
    SpreadsheetApp.flush();
    return { sheet: copy, rows: n };
  } catch (e) {
    try { ss.deleteSheet(copy); } catch (e2) { /* σβήνεται την επόμενη φορά */ }
    throw e;
  }
}

// ---------------------------------------------------------------------------------------------
// PDF v2 (2.11.0): τρεις σελίδες για τον προπονητή πριν από τους πίνακες
//
// 1. Ο αγώνας με μια ματιά: ο χρόνος, η διαφορά από το ατομικό ρεκόρ και από την αναφορά του αγώνα, οι φάσεις που αθροίζουν τον
//    τελικό χρόνο (εκκίνηση, κολύμβηση, στροφές, τερματισμός) με το πού κερδήθηκε και πού χάθηκε χρόνος, τα τρία σημεία του αγώνα
//    και ο πίνακας ανά 50.
// 2. Εκκίνηση, στροφές, τερματισμός: οι στιγμές με τους χρόνους τους, πίνακας αγώνας / ρεκόρ / αναφορά και μία πρόταση για το τι
//    σημαίνουν.
// 3. Κολύμβηση: η ταχύτητα της καθαρής κολύμβησης, η συχνότητα και το μήκος χεριάς σε γραφήματα με το ρεκόρ και την αναφορά, και οι
//    όροι με απλά λόγια.
// Ακολουθεί η πλήρης αναφορά (οι πίνακες και τα γραφήματα), ίδια όπως πριν, στο ίδιο PDF. Όπως η σελίδα «Με μια ματιά» της 2.8.0:
// γραμμές στην αρχή ενός αντιγράφου του φύλλου, κάθε σελίδα ακριβώς μία σελίδα του PDF. Με το Script Property SWIM_PDF_STYLE = v1, η
// μία σελίδα της 2.8.0. Ρεκόρ: η ανάλυση του PB (Αυτόματα: ο καλύτερος χρόνος του αθλητή στο αγώνισμα ως την ημέρα του αγώνα).
// Αναφορά: αυτή που διάλεξε ο αναλυτής για τον αγώνα (το Δ στο βίντεο).
// ---------------------------------------------------------------------------------------------

/** Τα χρώματα του PDF v2: μπλε το κέρδος (πιο γρήγορα), πορτοκαλί η απώλεια (πιο αργά), όπως στη μακέτα. */
var SWIM_V2_COLORS = {
  ink: '#13171C', text: '#3F4752', dim: '#5F6874', line: '#D5DBE2', light: '#E6EAEF', accent: '#0B5C8A',
  gain: '#1C55B8', gainMark: '#2E6BD6', gainBg: '#EEF3FC', gainBg2: '#E1EAFB',
  loss: '#A24A07', lossMark: '#E57B22', lossBg: '#FDF3EA',
  card: '#F5F7FA', soft: '#F3F5F8', white: '#FFFFFF',
  race: '#2E6BD6', pb: '#8A94A3', ref: '#3F4752'
};

/** Η μορφή του PDF: 'v2' (2.11.0, τρεις σελίδες πριν από τους πίνακες) ή 'v1' (η σελίδα «Με μια ματιά» της 2.8.0). */
function swimPdfStyle_() {
  try { return String(swimProps_().getProperty('SWIM_PDF_STYLE') || '').toLowerCase() === 'v1' ? 'v1' : 'v2'; } catch (e) { return 'v2'; }
}

/** Διαφορά χρόνου με βελάκι: ↓ 0.08 (πιο γρήγορα), ↑ 0.06 (πιο αργά), = 0.00· κενό χωρίς τιμή. */
function swimV2Delta_(v) {
  if (v === null || v === undefined || !isFinite(v)) return '';
  var a = Math.round(Math.abs(v) * 100) / 100;
  if (a < 0.005) return '= 0.00';
  return (v < 0 ? '↓ ' : '↑ ') + a.toFixed(2);
}

/** Διαφορά χρόνου με πρόσημο (−0.53 / +0.42) για τα μεγάλα νούμερα. */
function swimV2Signed_(v) {
  if (v === null || v === undefined || !isFinite(v)) return '';
  var a = Math.round(Math.abs(v) * 100) / 100;
  return (a < 0.005 ? '±' : (v < 0 ? '−' : '+')) + a.toFixed(2);
}

/** 'gain' (πιο γρήγορα), 'loss' (πιο αργά), 'even' ή null (χωρίς τιμή), για διαφορές χρόνου. */
function swimV2Tone_(v) {
  if (v === null || v === undefined || !isFinite(v)) return null;
  return v < -0.005 ? 'gain' : (v > 0.005 ? 'loss' : 'even');
}

function swimV2Sub_(a, b) {
  return a !== null && a !== undefined && b !== null && b !== undefined && isFinite(a) && isFinite(b) ? a - b : null;
}

/** Ο χρόνος από from έως to σε έναν πίνακα χρόνων { d: t } (0 = το σήμα), αλλιώς null. */
function swimV2Span_(times, from, to) {
  if (!times) return null;
  var a = from === 0 ? 0 : times[from], b = times[to];
  return a !== undefined && b !== undefined && a !== null && b !== null && b > a ? b - a : null;
}

/**
 * Οι φάσεις που αθροίζουν τον τελικό χρόνο: εκκίνηση (0–15), κολύμβηση, στροφή (−5/+15 γύρω από κάθε τοίχο), τερματισμός (τα
 * τελευταία 5), με τον χρόνο τους στον αγώνα, στο ρεκόρ και στην αναφορά. [{ kind, from, to, wall, t, pb, ref, dPb, dRef }]
 */
function swimV2Phases_(race, own, pbT, refT) {
  var D = race.distance, P = race.pool, out = [];
  var add = function (kind, from, to, wall) {
    if (!(to > from + 1e-9)) return;
    var t = swimV2Span_(own, from, to), pb = swimV2Span_(pbT, from, to), ref = swimV2Span_(refT, from, to);
    out.push({ kind: kind, from: from, to: to, wall: wall || null, t: t, pb: pb, ref: ref, dPb: swimV2Sub_(t, pb), dRef: swimV2Sub_(t, ref) });
  };
  var startEnd = Math.min(15, D - 5);
  add('start', 0, startEnd);
  var prev = startEnd;
  for (var w = P; w < D - 1e-9; w += P) {
    add('swim', prev, w - 5);
    add('turn', w - 5, Math.min(w + 15, D - 5), w);
    prev = Math.min(w + 15, D - 5);
  }
  add('swim', prev, D - 5);
  add('finish', D - 5, D);
  return out;
}

/** Οι φάσεις σε τέσσερις ομάδες (εκκίνηση, όλη η κολύμβηση, όλες οι στροφές, τερματισμός), όταν είναι πολλές για κάρτες. */
function swimV2PhaseGroups_(phases) {
  var kinds = ['start', 'swim', 'turn', 'finish'], out = [];
  kinds.forEach(function (kind) {
    var list = phases.filter(function (p) { return p.kind === kind; });
    if (!list.length) return;
    var sum = function (key) {
      var s = 0;
      for (var i = 0; i < list.length; i++) { if (list[i][key] === null || list[i][key] === undefined) return null; s += list[i][key]; }
      return s;
    };
    var t = sum('t'), pb = sum('pb'), ref = sum('ref');
    out.push({ kind: kind, group: true, count: list.length, from: list[0].from, to: list[list.length - 1].to, t: t, pb: pb, ref: ref,
      dPb: swimV2Sub_(t, pb), dRef: swimV2Sub_(t, ref) });
  });
  return out;
}

/** Το όνομα μιας φάσης για τις κάρτες και η απόστασή της. */
function swimV2PhaseName_(p, U) {
  if (p.kind === 'start') return swimT_('Εκκίνηση');
  if (p.kind === 'finish') return swimT_('Τερματισμός');
  if (p.kind === 'turn') return p.group ? swimT_('Στροφές') : swimT_('Στροφή');
  return swimT_('Κολύμβηση');
}

/** (2.36.0) Ένα κείμενο της 2ης έκδοσης του φύλλου με το «15» ως το σημάδι των 15 μ. στις γιάρδες με mark15 (d.m15race). */
function swimV2M_(d, s) {
  return d && d.m15race ? swimMark15Text_(d.m15race, s) : s;
}

function swimV2PhaseRange_(p, U, d) {
  if (p.group && p.kind === 'turn') return swimV2M_(d, swimTF_('{0} × −5/+15{1}', p.count, U));
  // (2.36.0) Γιάρδες με mark15: «0–16.4», «16.4–20».
  var lab = function (x) { return d && d.m15race ? swimDLabel_(d.m15race, x) : x; };
  if (p.group && p.kind === 'swim') return p.count > 1 ? swimT_('όλα τα μήκη') : lab(p.from) + '–' + lab(p.to) + U;
  return lab(p.from) + '–' + lab(p.to) + U;
}

/** Η φάση ως υποκείμενο πρότασης: «Η εκκίνηση», «Η στροφή στα 50μ.», «Η κολύμβηση στα 15–45μ.», «Ο τερματισμός». */
function swimV2PhaseSubject_(p, U, d) {
  if (p.kind === 'start') return swimT_('Η εκκίνηση');
  if (p.kind === 'finish') return swimT_('Ο τερματισμός');
  if (p.kind === 'turn') return p.group ? swimT_('Οι στροφές') : swimTF_('Η στροφή στα {0}{1}', p.wall, U);
  var lab = function (x) { return d && d.m15race ? swimDLabel_(d.m15race, x) : x; };
  return p.group ? swimT_('Η κολύμβηση') : swimTF_('Η κολύμβηση στα {0}–{1}{2}', lab(p.from), lab(p.to), U);
}

/**
 * Συχνότητα (κύκλοι/λεπτό) και μήκος χεριάς (μ.) της καθαρής κολύμβησης ανάμεσα σε δύο αποστάσεις, από τις γραμμές μιας ανάλυσης
 * (2.11.0: η συχνότητα από τη μία συχνότητα κάθε τμήματος, σταθμισμένη με τον χρόνο, όπως στον πίνακα).
 */
function swimV2Stroke_(analysis, from, to) {
  var cyc = 0, t = 0, s = 0, d = 0;
  ((analysis && analysis.rows) || []).forEach(function (r) {
    if (r.sr === null || r.sr === undefined || r.prevD < from - 1e-9 || r.d > to + 1e-9 || !(r.segTime > 0) || !r.strokes) return;
    // 2.19.0: οι χεριές από τη συχνότητα του τμήματος (όπως στα 50άρια): μήκος χεριάς = μέτρα ÷ αυτές.
    var c = r.sr * r.segTime / 60, n = c * (r.ppc || swimPressesPerCycle_(r.style));
    cyc += c; t += r.segTime; s += n;
    d += r.dps * n;
  });
  return { sr: t > 0 ? cyc * 60 / t : null, dps: s > 0 ? d / s : null };
}

/** Μια τιμή του αναλυτή (manual), αλλιώς η αυτόματη. */
function swimV2Manual_(race, key, auto) {
  var v = race && race.manual ? swimNum_(race.manual[key]) : null;
  return v !== null ? v : (auto === undefined ? null : auto);
}

/**
 * (2.15.0) Πού βγήκε το κεφάλι στη στροφή (μ. από τον τοίχο): τα μέτρα κάτω από το νερό του Kinovea (αυτά στέλνει· το breakoutDist
 * δεν στέλνεται για τις στροφές και η έξοδος έμενε κενή), όχι όταν είναι εκτίμηση από τους χρόνους.
 */
function swimV2TurnBreakoutDist_(race, wall) {
  var m = race && race.manual && race.manual.turns ? race.manual.turns[String(wall)] : null;
  if (!m) return null;
  var typed = swimNum_(m.breakoutDist);
  if (typed !== null) return typed;
  return m.underwaterEstimated ? null : swimNum_(m.underwaterDist);
}

/** Η στροφή ενός τοίχου μιας ανάλυσης (με τα χειροκίνητα του αναλυτή), αλλιώς null. */
function swimV2Turn_(race, analysis, wall) {
  if (!analysis) return null;
  var t = (analysis.turns || []).filter(function (x) { return x.wall === wall && !x.exchange; })[0];
  if (!t) return null;
  var n = swimQuickNum_;
  return {
    wall: wall, in5: n(t.in5), out15: n(t.out15), inOut: n(t.inOut),
    turnTime: swimManualTurn_(race, wall, 'turnTime', n(t.turnTime)),
    kicks: swimManualTurn_(race, wall, 'kicks', n(t.kicks)),
    breakoutDist: swimV2TurnBreakoutDist_(race, wall),
    breakout: n(t.breakout), tWall: n(t.tWall)
  };
}

/** Τα δεδομένα των τριών σελίδων (καθαρή συνάρτηση, για τα tests). */
function swimV2Data_(race, analysis, extras, kpi) {
  var q = swimQuickLookData_(race, analysis, extras, kpi, '50');
  var x = extras || {}, n = swimQuickNum_, U = q.U;
  var pbA = x.pb ? x.pb.analysis : null, refA = x.elite ? x.elite.analysis : null;
  var pbR = x.pb ? x.pb.race : null, refR = x.elite ? x.elite.race : null;
  var own = swimQuickTimes_(analysis), pbT = pbA ? swimQuickTimes_(pbA) : null, refT = refA ? swimQuickTimes_(refA) : null;
  var D = race.distance;
  var d = { U: U, ft: q.ft, dq: q.dq, avgVel: q.avgVel, strokes: q.strokes, sr: q.sr, dps: q.dps, dak: q.dak, halves: q.halves,
    distance: D, pool: race.pool };
  // (2.36.0) Γιάρδες με mark15: το «15» των ετικετών ως το σημάδι των 15 μ. (swimV2M_).
  if (swimYdMark_(race)) d.m15race = { poolUnit: 'yd', pool: race.pool, mark15: race.mark15 };
  // 2.15.0: η μικτή ατομική: η συχνότητα, το μήκος χεριάς και η ταχύτητα δεν συγκρίνονται από στυλ σε στυλ.
  d.im = race.style === 'im' && !race.relay;
  d.pb = q.pb ? { time: q.pb.time, delta: q.pb.delta, date: pbR ? String(pbR.date || '') : '', competition: pbR ? String(pbR.competition || '') : '' } : null;
  d.ref = q.ref ? { time: q.ref.time, delta: q.ref.delta, name: q.ref.name } : null;
  d.has = { pb: !!pbT, ref: !!refT };

  // Ο αθλητής και ο αγώνας.
  var styleName = swimStyleName_(race.style) || race.style;
  d.head = {
    athlete: String(race.athlete || '') || swimT_('Αγώνας'),
    event: [D + U + ' ' + styleName, swimL_(race.round), swimT_('Πισίνα ') + swimPoolLabel_(race, true),
      race.lane ? swimTF_('Διάδρομος {0}', race.lane) : '', race.dq ? swimT_('Ακύρωση (DQ)') : ''].filter(function (v) { return v; }).join(' · '),
    short: [String(race.athlete || ''), D + U + ' ' + styleName, swimL_(race.round)].filter(function (v) { return v; }).join(' · '),
    competition: String(race.competition || ''),
    where: [race.location, race.date].filter(function (v) { return v; }).join(' · '),
    date: String(race.date || ''),
    club: String(race.club || '')
  };

  // Οι φάσεις (κάρτες: έως πέντε μία-μία, αλλιώς σε τέσσερις ομάδες).
  d.phases = swimV2Phases_(race, own, pbT, refT);
  d.cards = d.phases.length <= 5 ? d.phases : swimV2PhaseGroups_(d.phases);

  // Ανά 50 (έως τα 400), ανά 100 (έως τα 800), αλλιώς ανά 100 ή 200 ώστε να χωρούν.
  d.per = swimV2Per_(race, analysis, pbA, refA, kpi, D <= 400 ? 50 : 100);

  // Εκκίνηση.
  var st = analysis.start || {}, pst = pbA ? (pbA.start || {}) : {};
  d.start = {
    reaction: swimV2Manual_(race, 'reaction', null), pbReaction: pbR ? swimV2Manual_(pbR, 'reaction', null) : null,
    // 2.27.0: η είσοδος του κεφαλιού (Kinovea 2.41.0)· σε ανάλυση πριν από αυτό, των χεριών (ή των ισχίων).
    entry: n(st.entryTime), entryHead: swimEntryHead_(race),
    entryDist: swimEntryHead_(race) ? swimV2Manual_(race, 'entryDistHead', null) : swimV2Manual_(race, 'entryDistHands', swimV2Manual_(race, 'entryDistHips', null)),
    kicks: n(st.kicks), pbKicks: n(pst.kicks),
    breakout: n(st.breakout), breakoutDist: swimV2Manual_(race, 'breakoutDist', null), pbBreakoutDist: pbR ? swimV2Manual_(pbR, 'breakoutDist', null) : null,
    t15: own[15] !== undefined ? own[15] : null, pb15: pbT && pbT[15] !== undefined ? pbT[15] : null, ref15: refT && refT[15] !== undefined ? refT[15] : null
  };
  d.start.d15Pb = swimV2Sub_(d.start.t15, d.start.pb15);
  d.start.d15Ref = swimV2Sub_(d.start.t15, d.start.ref15);

  // Στροφές (χωρίς τις αλλαγές των σκυταλοδρομιών).
  d.turns = (analysis.turns || []).filter(function (t) { return !t.exchange; }).map(function (t) {
    var own1 = swimV2Turn_(race, analysis, t.wall), pb1 = pbA ? swimV2Turn_(pbR, pbA, t.wall) : null;
    var refIn = refT ? swimV2Span_(refT, t.wall - 5, t.wall) : null, refOut = refT ? swimV2Span_(refT, t.wall, t.wall + 15) : null;
    var refInOut = refT ? swimV2Span_(refT, t.wall - 5, t.wall + 15) : null;
    own1.pb = pb1;
    own1.ref = { in5: refIn, out15: refOut, inOut: refInOut };
    own1.dPb = swimV2Sub_(own1.inOut, pb1 ? pb1.inOut : null);
    own1.dRef = swimV2Sub_(own1.inOut, refInOut);
    return own1;
  });

  // Τερματισμός.
  var fin = analysis.finish || {}, pfin = pbA ? (pbA.finish || {}) : {};
  d.finish = {
    last15: n(fin.last15), last5: n(fin.last5), lastStroke: n(fin.lastStrokeGap), t: n(fin.tFinish),
    at15: own[D - 15] !== undefined ? own[D - 15] : null, at5: own[D - 5] !== undefined ? own[D - 5] : null,
    pbLast15: n(pfin.last15), pbLast5: n(pfin.last5), pbLastStroke: n(pfin.lastStrokeGap),
    refLast15: refT ? swimV2Span_(refT, D - 15, D) : null, refLast5: refT ? swimV2Span_(refT, D - 5, D) : null
  };

  // Η καθαρή κολύμβηση ανά τμήμα (σελίδα 3).
  d.clean = swimV2Clean_(race, analysis, pbA, refA);
  d.points = swimV2Points_(race, d, analysis, pbA, pbR);
  return d;
}

/** Οι γραμμές του πίνακα ανά 50 (ή 100): χρόνος του τμήματος, διαφορές από το ρεκόρ και την αναφορά, συχνότητα, μήκος χεριάς, ΔΑΚ. */
function swimV2Per_(race, analysis, pbA, refA, kpi, step) {
  var own = swimQuickTimes_(analysis), pbT = pbA ? swimQuickTimes_(pbA) : null, refT = refA ? swimQuickTimes_(refA) : null;
  var D = race.distance, U = swimUnitLabel_(race), out = [];
  var dak50 = {};
  ((kpi && Array.isArray(kpi.dak50)) ? kpi.dak50 : []).forEach(function (x) { if (x && x.v !== null && x.v !== undefined) dak50[x.k * 50] = x.v; });
  (analysis.blocks || []).forEach(function (b) { if (dak50[b.to] === undefined && b.dak !== null && b.dak !== undefined) dak50[b.to] = b.dak; });
  for (var b = 0; b + step <= D + 1e-9; b += step) {
    var e = b + step;
    var t = swimV2Span_(own, b, e);
    var st = swimV2Stroke_(analysis, b, e);
    var dak = null;
    if (step === 50) dak = dak50[e] !== undefined ? dak50[e] : null;
    else {
      var v = [dak50[b + 50], dak50[e]].filter(function (x) { return x !== undefined && x !== null; });
      dak = v.length ? v.reduce(function (a, c) { return a + c; }, 0) / v.length : null;
    }
    out.push({ from: b, to: e, label: b + '–' + e + U, t: t, dPb: swimV2Sub_(t, swimV2Span_(pbT, b, e)), dRef: swimV2Sub_(t, swimV2Span_(refT, b, e)),
      sr: st.sr, dps: st.dps, dak: dak });
  }
  return { step: step, rows: out };
}

/**
 * Η καθαρή κολύμβηση ανά τμήμα (τα τμήματα χωρίς εκκίνηση, στροφές και τερματισμό): ταχύτητα, συχνότητα και μήκος χεριάς του
 * αγώνα, του ρεκόρ και της αναφοράς, με τα μήκη (για τις γραμμές των τοίχων στα γραφήματα).
 */
function swimV2Clean_(race, analysis, pbA, refA) {
  var byKey = function (a) {
    var m = {};
    ((a && a.rows) || []).forEach(function (r) { if (r.isFree) m[r.prevD + '-' + r.d] = r; });
    return m;
  };
  var pb = byKey(pbA), ref = byKey(refA), P = race.pool;
  var cats = [], speed = { race: [], pb: [], ref: [] }, sr = { race: [], pb: [], ref: [] }, dps = { race: [], pb: [], ref: [] }, lengths = [], styles = [];
  var n = swimQuickNum_;
  (analysis.rows || []).forEach(function (r) {
    if (!r.isFree || r.t === null) return;
    var key = r.prevD + '-' + r.d, p = pb[key], f = ref[key];
    cats.push(r.prevD + '–' + r.d);
    styles.push(swimStyleAt_(race, r.d));
    lengths.push(Math.floor((r.prevD + 1e-9) / P));
    speed.race.push(n(r.vel)); speed.pb.push(p ? n(p.vel) : null); speed.ref.push(f ? n(f.vel) : null);
    sr.race.push(n(r.sr)); sr.pb.push(p ? n(p.sr) : null); sr.ref.push(f ? n(f.sr) : null);
    dps.race.push(n(r.dps)); dps.pb.push(p ? n(p.dps) : null); dps.ref.push(f ? n(f.dps) : null);
  });
  return { cats: cats, lengths: lengths, speed: speed, sr: sr, dps: dps, styles: styles };
}

// ---- PDF v2: τα κείμενα (τα τρία σημεία, το «τι σημαίνει» κάθε κάρτας, οι προτάσεις κάτω από τα γραφήματα)

/** Μια τιμή με n δεκαδικά, κενό χωρίς τιμή. */
function swimV2F_(v, k) {
  return swimQuickFixed_(v, k === undefined ? 2 : k);
}

/** «αντίδραση 0.58 (ρεκόρ 0.61)»: μια τιμή του αγώνα με του ρεκόρ σε παρένθεση (όταν υπάρχει). */
function swimV2With_(template, own, pb, digits, U) {
  if (own === null || own === undefined || !isFinite(own)) return '';
  var a = swimV2F_(own, digits), b = pb === null || pb === undefined || !isFinite(pb) ? '' : swimV2F_(pb, digits);
  var text = swimTF_(template, a, U || '');
  // 2.15.0: η μονάδα μετά την τιμή του ρεκόρ μόνο όταν είναι η μονάδα της τιμής ({0}{1}): «τα 15μ. … σε 6.35 (ρεκόρ 6.40)», όχι «6.40μ.».
  return b ? text + swimTF_(' (ρεκόρ {0}{1})', b, template.indexOf('{0}{1}') >= 0 ? (U || '') : '') : text;
}

/** Οι λεπτομέρειες μιας φάσης απέναντι στο ρεκόρ: αντίδραση, έξοδος, δελφινισμοί, περιστροφή, συχνότητα, μήκος χεριάς… */
function swimV2Details_(p, d, analysis, pbA) {
  var U = d.U, out = [];
  var push = function (s) { if (s) out.push(s); };
  if (p.kind === 'start') {
    var s = d.start;
    push(swimV2With_('αντίδραση {0}', s.reaction, s.pbReaction, 2));
    push(swimV2With_('έξοδος από το νερό στα {0}{1}', s.breakoutDist, s.pbBreakoutDist, 1, U));
    if (s.kicks !== null && s.kicks > 0) push(swimV2With_('{0} δελφινισμοί', s.kicks, s.pbKicks, 0));
  } else if (p.kind === 'turn' && !p.group) {
    var t = d.turns.filter(function (x) { return x.wall === p.wall; })[0];
    if (t) {
      var pt = t.pb || {};
      push(swimV2With_('χρόνος στροφής {0} δλ.', t.turnTime, pt.turnTime, 2));
      push(swimV2With_('έξοδος από το νερό στα {0}{1}', t.breakoutDist, pt.breakoutDist, 1, U));
      if (t.kicks !== null && t.kicks > 0) push(swimV2With_('{0} δελφινισμοί', t.kicks, pt.kicks, 0));
      if (!out.length) push(swimV2With_('τα 15{1} μετά τον τοίχο σε {0}', t.out15, pt.out15, 2, U));
    }
  } else if (p.kind === 'swim') {
    var a = swimV2Stroke_(analysis, p.group ? 0 : p.from, p.group ? d.distance : p.to);
    var b = pbA ? swimV2Stroke_(pbA, p.group ? 0 : p.from, p.group ? d.distance : p.to) : { sr: null, dps: null };
    push(swimV2With_('συχνότητα {0} κύκλοι/λεπτό', a.sr, b.sr, 1));
    push(swimV2With_('μήκος χεριάς {0} μ.', a.dps, b.dps, 2));
  } else if (p.kind === 'finish') {
    push(swimV2With_('τελευταία χεριά {0} δλ. πριν τον τοίχο', d.finish.lastStroke, d.finish.pbLastStroke, 2));
  }
  return out;
}

/** «0.31 πιο γρήγορα από το ρεκόρ» / «… πιο αργά από την αναφορά». */
function swimV2Versus_(delta, vsPb) {
  var a = swimV2F_(Math.abs(delta), 2);
  if (Math.abs(delta) < 0.005) return vsPb ? swimT_('ίδιος χρόνος με το ρεκόρ') : swimT_('ίδιος χρόνος με την αναφορά');
  if (delta < 0) return vsPb ? swimTF_('{0} πιο γρήγορα από το ρεκόρ', a) : swimTF_('{0} πιο γρήγορα από την αναφορά', a);
  return vsPb ? swimTF_('{0} πιο αργά από το ρεκόρ', a) : swimTF_('{0} πιο αργά από την αναφορά', a);
}

function swimV2Sentence_(text) {
  text = String(text || '').replace(/\s+/g, ' ').trim();
  if (!text) return '';
  text = text.charAt(0).toUpperCase() + text.substring(1);
  return /[.!;]$/.test(text) ? text : text + '.';
}

/**
 * Τα τρία σημεία του αγώνα: η φάση που κέρδισε τον περισσότερο χρόνο και αυτή που έχασε (από το ρεκόρ, αλλιώς από την αναφορά),
 * ο ρυθμός (1ο / 2ο μισό), και ό,τι άλλο λείπει ως τα τρία (εκκίνηση, στροφές, χεριές). [{ title, text, tone }]
 */
function swimV2Points_(race, d, analysis, pbA) {
  var out = [], U = d.U, T = swimFormatTime_;
  var base = d.has.pb ? 'dPb' : (d.has.ref ? 'dRef' : null);
  var used = {};
  if (base) {
    var with1 = d.phases.filter(function (p) { return p[base] !== null && p[base] !== undefined; });
    var best = with1.reduce(function (a, p) { return a === null || p[base] < a[base] ? p : a; }, null);
    var worst = with1.reduce(function (a, p) { return a === null || p[base] > a[base] ? p : a; }, null);
    var describe = function (p, gain) {
      var details = base === 'dPb' ? swimV2Details_(p, d, analysis, pbA) : [];
      var text = swimV2Versus_(p[base], base === 'dPb') + (details.length ? ': ' + details.join(', ') : '');
      if (base === 'dPb' && p.dRef !== null && p.dRef !== undefined) text += swimTF_('· από την αναφορά {0}', swimV2Delta_(p.dRef));
      out.push({ title: gain ? swimTF_('{0} κέρδισε τον περισσότερο χρόνο', swimV2PhaseSubject_(p, U, d))
        : swimTF_('{0} έχασε τον περισσότερο χρόνο', swimV2PhaseSubject_(p, U, d)), text: swimV2Sentence_(text), tone: gain ? 'gain' : 'loss' });
      used[p.kind + p.from] = true;
    };
    // Μόνο διαφορές που μετρούν (από 0.05 δλ.): μια μικρότερη δεν είναι «το» σημείο του αγώνα.
    if (best && best[base] <= -0.05) describe(best, true);
    if (worst && worst[base] >= 0.05 && worst !== best) describe(worst, false);
  }

  // Ο ρυθμός: το 2ο μισό απέναντι στο 1ο, με τη συχνότητα και την πιο αργή κολύμβηση.
  if (d.halves && out.length < 3) {
    var diff = d.halves.second - d.halves.first;
    var half = String(d.halves.at);
    var title = diff >= 0 ? swimTF_('Το 2ο {1} ήταν {0} πιο αργό από το 1ο', swimV2F_(diff, 2), half)
      : swimTF_('Το 2ο {1} ήταν {0} πιο γρήγορο από το 1ο', swimV2F_(-diff, 2), half);
    var parts = [];
    // 2.15.0: στη μικτή τα δύο μισά είναι άλλα στυλ: χωρίς συχνότητα, μήκος χεριάς και την πιο αργή κολύμβηση.
    var first = !d.im ? swimV2Stroke_(analysis, 0, d.halves.at) : { sr: null, dps: null };
    var second = !d.im ? swimV2Stroke_(analysis, d.halves.at, d.distance) : { sr: null, dps: null };
    if (first.sr !== null && second.sr !== null && Math.abs(second.sr - first.sr) >= 0.5)
      parts.push(swimTF_(second.sr < first.sr ? 'η συχνότητα των χεριών έπεσε από {0} σε {1} κύκλους/λεπτό' : 'η συχνότητα των χεριών ανέβηκε από {0} σε {1} κύκλους/λεπτό',
        swimV2F_(first.sr, 1), swimV2F_(second.sr, 1)));
    if (first.dps !== null && second.dps !== null && Math.abs(second.dps - first.dps) >= 0.02)
      parts.push(swimTF_(second.dps < first.dps ? 'το μήκος χεριάς έπεσε από {0} σε {1} μ.' : 'το μήκος χεριάς ανέβηκε από {0} σε {1} μ.',
        swimV2F_(first.dps, 2), swimV2F_(second.dps, 2)));
    var vels = [];
    d.clean.cats.forEach(function (c, i) { if (d.clean.speed.race[i] !== null && !d.im) vels.push({ c: c, v: d.clean.speed.race[i] }); });
    var low = vels.length >= 2 ? vels.reduce(function (a, b) { return b.v < a.v ? b : a; }) : null;
    var high = vels.length >= 2 ? vels.reduce(function (a, b) { return b.v > a.v ? b : a; }) : null;
    if (low) parts.push(swimTF_('η χαμηλότερη ταχύτητα κολύμβησης στα {0}{1} ({2} μ./δλ.)', low.c, U, swimV2F_(low.v, 2)));
    var drop = low && high && high.v > 0 ? (high.v - low.v) / high.v : 0;
    out.push({ title: title, text: swimV2Sentence_(parts.join(', ')), tone: diff > 0 && drop >= 0.08 ? 'loss' : 'accent' });
  }

  // Ως τα τρία: η εκκίνηση, οι στροφές, οι χεριές του αγώνα (χωρίς σύγκριση).
  if (out.length < 3 && !used['start0']) {
    var s = d.start, sp = [];
    if (s.reaction !== null) sp.push(swimTF_('αντίδραση {0}', swimV2F_(s.reaction, 2)));
    if (s.breakoutDist !== null) sp.push(swimTF_('έξοδος από το νερό στα {0}{1}', swimV2F_(s.breakoutDist, 1), U));
    if (s.kicks !== null && s.kicks > 0) sp.push(swimTF_('{0} δελφινισμοί', s.kicks));
    if (s.t15 !== null) sp.push(swimV2M_(d, swimTF_('τα 15{0} σε {1}', U, T(s.t15))) + (s.d15Pb !== null ? ' (' + swimV2Versus_(s.d15Pb, true) + ')' : ''));
    var startTitle = s.d15Pb !== null && Math.abs(s.d15Pb) >= 0.005 ? (s.d15Pb < 0 ? swimT_('Εκκίνηση πιο γρήγορη από το ρεκόρ') : swimT_('Εκκίνηση πιο αργή από το ρεκόρ'))
      : swimT_('Η εκκίνηση');
    if (sp.length) out.push({ title: startTitle, text: swimV2Sentence_(sp.join(', ')), tone: s.d15Pb !== null ? (s.d15Pb < 0 ? 'gain' : 'loss') : 'accent' });
  }
  if (out.length < 3) {
    var timed = d.turns.filter(function (t) { return t.inOut !== null; });
    if (timed.length) {
      var fast = timed.reduce(function (a, t) { return t.inOut < a.inOut ? t : a; });
      var text2 = timed.length > 1
        ? swimTF_('η πιο γρήγορη στα {0}{1} ({2}), μέσος όρος {3}', fast.wall, U, swimV2F_(fast.inOut, 2),
          swimV2F_(timed.reduce(function (a, t) { return a + t.inOut; }, 0) / timed.length, 2))
        : swimTF_('στα {0}{1}: {2}', fast.wall, U, swimV2F_(fast.inOut, 2));
      out.push({ title: swimV2M_(d, swimT_('Οι στροφές (−5/+15)')), text: swimV2Sentence_(text2), tone: 'accent' });
    }
  }
  if (out.length < 3 && (d.sr !== null || d.dps !== null)) {
    var t3 = [d.sr !== null ? swimTF_('συχνότητα {0} κύκλοι/λεπτό', swimV2F_(d.sr, 1)) : '', d.dps !== null ? swimTF_('μήκος χεριάς {0} μ.', swimV2F_(d.dps, 2)) : '',
      d.dak !== null ? swimTF_('ΔΑΚ {0}', swimV2F_(d.dak, 2)) : ''].filter(function (v) { return v; });
    out.push({ title: swimT_('Οι χεριές'), text: swimV2Sentence_(t3.join(', ')), tone: 'accent' });
  }
  return out.slice(0, 3);
}

/** Το «τι σημαίνει» της κάρτας της εκκίνησης: { title, text, tone }. */
function swimV2StartMeaning_(d) {
  var s = d.start, U = d.U, parts = [];
  var tone = s.d15Pb !== null ? swimV2Tone_(s.d15Pb) : swimV2Tone_(s.d15Ref);
  var outcome = '';
  if (s.d15Pb !== null) outcome = swimV2Outcome_(s.d15Pb, swimV2M_(d, swimTF_('ως τα 15{0}', U)), true);
  else if (s.d15Ref !== null) outcome = swimV2Outcome_(s.d15Ref, swimV2M_(d, swimTF_('ως τα 15{0}', U)), false);
  var details = swimV2Details_({ kind: 'start', from: 0 }, d, null, null);
  if (outcome) parts.push(outcome);
  if (details.length) parts.push(swimV2Sentence_(details.join(', ')));
  if (s.d15Pb !== null && s.d15Ref !== null) parts.push(swimTF_('Από την αναφορά: {0}.', swimV2Delta_(s.d15Ref)));
  if (!parts.length && s.t15 !== null) parts.push(swimV2M_(d, swimTF_('Τα 15{0} σε {1}.', U, swimFormatTime_(s.t15))));
  return swimV2Meaning_(parts.join(' '), tone);
}

/** «Κέρδος 0.08 ως τα 15μ. σε σχέση με το ρεκόρ.» */
function swimV2Outcome_(delta, where, vsPb) {
  var a = swimV2F_(Math.abs(delta), 2);
  if (Math.abs(delta) < 0.005) return vsPb ? swimTF_('Ίδιος χρόνος {0} με το ρεκόρ.', where) : swimTF_('Ίδιος χρόνος {0} με την αναφορά.', where);
  if (delta < 0) return vsPb ? swimTF_('Κέρδος {0} {1} σε σχέση με το ρεκόρ.', a, where) : swimTF_('Κέρδος {0} {1} σε σχέση με την αναφορά.', a, where);
  return vsPb ? swimTF_('Απώλεια {0} {1} σε σχέση με το ρεκόρ.', a, where) : swimTF_('Απώλεια {0} {1} σε σχέση με την αναφορά.', a, where);
}

/** Ο τίτλος και το χρώμα του πλαισίου: δυνατό σημείο (κέρδος), να προσέξουμε (απώλεια), αλλιώς τι σημαίνει. */
function swimV2Meaning_(text, tone) {
  return { title: tone === 'gain' ? swimT_('ΔΥΝΑΤΟ ΣΗΜΕΙΟ') : (tone === 'loss' ? swimT_('ΝΑ ΠΡΟΣΕΞΟΥΜΕ') : swimT_('ΤΙ ΣΗΜΑΙΝΕΙ')), text: text, tone: tone || null };
}

/** Το «τι σημαίνει» μιας στροφής (μία κάρτα) ή όλων (πίνακας). */
function swimV2TurnMeaning_(d, turns) {
  var U = d.U, parts = [], tone = null;
  if (turns.length === 1) {
    var t = turns[0], base = t.dPb !== null ? 't' : (t.dRef !== null ? 'r' : null);
    if (base === 't') { parts.push(swimV2Outcome_(t.dPb, swimV2M_(d, swimT_('στη στροφή (−5/+15)')), true)); tone = swimV2Tone_(t.dPb); }
    else if (base === 'r') { parts.push(swimV2Outcome_(t.dRef, swimV2M_(d, swimT_('στη στροφή (−5/+15)')), false)); tone = swimV2Tone_(t.dRef); }
    var det = swimV2Details_({ kind: 'turn', wall: t.wall }, d, null, null);
    if (det.length) parts.push(swimV2Sentence_(det.join(', ')));
    if (base === 't' && t.dRef !== null) parts.push(swimTF_('Από την αναφορά: {0}.', swimV2Delta_(t.dRef)));
    return swimV2Meaning_(parts.join(' '), tone);
  }
  var timed = turns.filter(function (x) { return x.inOut !== null; });
  if (timed.length >= 2) {
    var fast = timed.reduce(function (a, x) { return x.inOut < a.inOut ? x : a; });
    var slow = timed.reduce(function (a, x) { return x.inOut > a.inOut ? x : a; });
    parts.push(swimTF_('Η πιο γρήγορη στροφή στα {0}{1} ({2}) και η πιο αργή στα {3}{1} ({4}).', fast.wall, U, swimV2F_(fast.inOut, 2), slow.wall, swimV2F_(slow.inOut, 2)));
  }
  var sum = function (key) {
    var withV = turns.filter(function (x) { return x[key] !== null && x[key] !== undefined; });
    return withV.length === turns.length && withV.length ? withV.reduce(function (a, x) { return a + x[key]; }, 0) : null;
  };
  var dPb = sum('dPb'), dRef = sum('dRef');
  if (dPb !== null) { parts.push(swimV2Outcome_(dPb, swimT_('σε όλες τις στροφές'), true)); tone = swimV2Tone_(dPb); }
  else if (dRef !== null) { parts.push(swimV2Outcome_(dRef, swimT_('σε όλες τις στροφές'), false)); tone = swimV2Tone_(dRef); }
  if (dPb !== null && dRef !== null) parts.push(swimTF_('Από την αναφορά: {0}.', swimV2Delta_(dRef)));
  return swimV2Meaning_(parts.join(' '), tone);
}

/** Το «τι σημαίνει» του τερματισμού. */
function swimV2FinishMeaning_(d) {
  var f = d.finish, U = d.U, parts = [], tone = null;
  var dPb = swimV2Sub_(f.last5, f.pbLast5), dRef = swimV2Sub_(f.last5, f.refLast5);
  if (dPb !== null) { parts.push(swimV2Outcome_(dPb, swimTF_('στα τελευταία 5{0}', U), true)); tone = swimV2Tone_(dPb); }
  else if (dRef !== null) { parts.push(swimV2Outcome_(dRef, swimTF_('στα τελευταία 5{0}', U), false)); tone = swimV2Tone_(dRef); }
  var det = swimV2Details_({ kind: 'finish' }, d, null, null);
  if (det.length) parts.push(swimV2Sentence_(det.join(', ')));
  if (dPb !== null && dRef !== null) parts.push(swimTF_('Από την αναφορά: {0}.', swimV2Delta_(dRef)));
  if (!parts.length && f.last5 !== null) parts.push(swimTF_('Τα τελευταία 5{0} σε {1}.', U, swimV2F_(f.last5, 2)));
  return swimV2Meaning_(parts.join(' '), tone);
}

/** Μέσος όρος των τιμών (χωρίς τις κενές). */
function swimV2Mean_(list) {
  var v = (list || []).filter(function (x) { return x !== null && x !== undefined && isFinite(x); });
  return v.length ? v.reduce(function (a, b) { return a + b; }, 0) / v.length : null;
}

/** Η πρόταση κάτω από το γράφημα της ταχύτητας. */
function swimV2SpeedText_(d) {
  var c = d.clean, U = d.U, parts = [];
  var mean = swimV2Mean_(c.speed.race), pbMean = swimV2SameMean_(c.speed.race, c.speed.pb), refMean = swimV2SameMean_(c.speed.race, c.speed.ref);
  if (mean === null) return '';
  var cmp = [];
  if (pbMean !== null) cmp.push(swimTF_('ρεκόρ {0}', swimV2F_(pbMean, 2)));
  if (refMean !== null) cmp.push(swimTF_('αναφορά {0}', swimV2F_(refMean, 2)));
  parts.push(cmp.length ? swimTF_('Μέση ταχύτητα καθαρής κολύμβησης {0} μ./δλ. ({1}).', swimV2F_(mean, 2), cmp.join(', '))
    : swimTF_('Μέση ταχύτητα καθαρής κολύμβησης {0} μ./δλ.', swimV2F_(mean, 2)));
  var idx = [];
  c.speed.race.forEach(function (v, i) { if (v !== null) idx.push(i); });
  // 2.15.0: όχι στη μικτή (η πιο αργή είναι πάντα το πρόσθιο).
  if (idx.length >= 2 && !d.im) {
    var hi = idx.reduce(function (a, i) { return c.speed.race[i] > c.speed.race[a] ? i : a; });
    var lo = idx.reduce(function (a, i) { return c.speed.race[i] < c.speed.race[a] ? i : a; });
    parts.push(swimTF_('Η πιο γρήγορη στα {0}{1} ({2}), η πιο αργή στα {3}{1} ({4}).', c.cats[hi], U, swimV2F_(c.speed.race[hi], 2), c.cats[lo], swimV2F_(c.speed.race[lo], 2)));
  }
  return parts.join(' ');
}

/**
 * (2.15.0) Ο μέσος όρος μιας σειράς (ρεκόρ, αναφορά) στα τμήματα του αγώνα, μόνο όταν τα έχει όλα: αλλιώς null (ένας μέσος όρος
 * σε άλλα τμήματα δεν συγκρίνεται με του αγώνα).
 */
function swimV2SameMean_(race, list) {
  var v = [];
  for (var i = 0; i < race.length; i++) {
    if (race[i] === null || race[i] === undefined || !isFinite(race[i])) continue;
    var w = list ? list[i] : null;
    if (w === null || w === undefined || !isFinite(w)) return null;
    v.push(w);
  }
  return swimV2Mean_(v);
}

/** (2.15.0) Η μικτή: η συχνότητα και το μήκος χεριάς κάθε στυλ (μέσοι όροι των τμημάτων του), χωρίς σύγκριση από στυλ σε στυλ. */
function swimV2ImStrokes_(d, idx) {
  var c = d.clean, by = {}, order = [];
  idx.forEach(function (i) {
    var s = c.styles[i];
    if (!by[s]) { by[s] = { sr: [], dps: [] }; order.push(s); }
    by[s].sr.push(c.sr.race[i]);
    by[s].dps.push(c.dps.race[i]);
  });
  return order.map(function (s) {
    return swimTF_('{0}: συχνότητα {1} κύκλοι/λεπτό, μήκος χεριάς {2} μ.', swimStyleName_(s) || s, swimV2F_(swimV2Mean_(by[s].sr), 1),
      swimV2F_(swimV2Mean_(by[s].dps), 2));
  }).join(' · ') + (order.length ? '.' : '');
}

/** Η πρόταση κάτω από τα γραφήματα της συχνότητας και του μήκους χεριάς: από πού έρχεται η αλλαγή της ταχύτητας. */
function swimV2StrokeText_(d) {
  var c = d.clean, idx = [];
  c.cats.forEach(function (x, i) { if (c.sr.race[i] !== null && c.dps.race[i] !== null) idx.push(i); });
  if (d.im && idx.length) return swimV2ImStrokes_(d, idx);
  if (idx.length < 2) {
    if (d.sr !== null || d.dps !== null) return swimV2Sentence_([d.sr !== null ? swimTF_('συχνότητα {0} κύκλοι/λεπτό', swimV2F_(d.sr, 1)) : '',
      d.dps !== null ? swimTF_('μήκος χεριάς {0} μ.', swimV2F_(d.dps, 2)) : ''].filter(function (v) { return v; }).join(', '));
    return '';
  }
  var a = idx[0], b = idx[idx.length - 1];
  var sr0 = c.sr.race[a], sr1 = c.sr.race[b], dp0 = c.dps.race[a], dp1 = c.dps.race[b];
  var text = swimTF_('Από τα {0} στα {1}{2}: συχνότητα {3} → {4} κύκλοι/λεπτό, μήκος χεριάς {5} → {6} μ.', c.cats[a], c.cats[b], d.U,
    swimV2F_(sr0, 1), swimV2F_(sr1, 1), swimV2F_(dp0, 2), swimV2F_(dp1, 2));
  var srDrop = sr0 > 0 ? (sr0 - sr1) / sr0 : 0, dpDrop = dp0 > 0 ? (dp0 - dp1) / dp0 : 0;
  // 2.15.0: μόνο όταν η ταχύτητα έπεσε (με τη συχνότητα να πέφτει και το μήκος χεριάς να ανεβαίνει περισσότερο, ανεβαίνει).
  var v0 = c.speed.race[a], v1 = c.speed.race[b];
  var speedDrop = v0 !== null && v1 !== null && v0 > 0 ? (v0 - v1) / v0 : 1 - (1 - srDrop) * (1 - dpDrop);
  if (speedDrop > 0.02 && (srDrop > 0.02 || dpDrop > 0.02)) text += ' ' + (srDrop >= dpDrop ? swimT_('Η πτώση της ταχύτητας έρχεται κυρίως από τη συχνότητα.')
    : swimT_('Η πτώση της ταχύτητας έρχεται κυρίως από το μήκος χεριάς.'));
  var pbSr = swimV2SameMean_(c.sr.race, c.sr.pb), pbDp = swimV2SameMean_(c.dps.race, c.dps.pb);
  if (pbSr !== null && pbDp !== null)
    text += ' ' + swimTF_('Στο ρεκόρ: συχνότητα {0}, μήκος χεριάς {1} μ. (μέσοι όροι).', swimV2F_(pbSr, 1), swimV2F_(pbDp, 2));
  return text;
}

/** Οι όροι με απλά λόγια: [[όρος, εξήγηση], …]. */
function swimV2Terms_(d) {
  var U = d.U, list = [
    [swimT_('Συχνότητα χεριών'), swimT_('πόσοι κύκλοι χεριών γίνονται σε ένα λεπτό (κύκλος = δύο χεριές στο ελεύθερο και στο ύπτιο, μία στην πεταλούδα και στο πρόσθιο).')],
    [swimT_('Μήκος χεριάς'), swimT_('πόσα μέτρα προχωρά ο αθλητής με κάθε χεριά.')],
    [swimT_('Καθαρή κολύμβηση'), swimV2M_(d, swimTF_('τα τμήματα χωρίς εκκίνηση, στροφές και τερματισμό (από 15{0} μετά τον τοίχο έως 5{0} πριν τον επόμενο).', U))],
    [swimT_('ΔΑΚ'), swimV2M_(d, swimTF_('χεριές και δευτερόλεπτα από τα 15{0} ως τον τοίχο, ανά 10μ.· όσο μικρότερος, τόσο πιο αποδοτικό το κολύμπι.', U))],
    [swimV2M_(d, swimT_('Στροφή −5/+15')), swimV2M_(d, swimTF_('ο χρόνος από 5{0} πριν έως 15{0} μετά τον τοίχο.', U))],
    [swimT_('Ρεκόρ'), swimT_('ο καλύτερος χρόνος του αθλητή στο αγώνισμα ως την ημέρα του αγώνα, από τους αγώνες που έχουν ανάλυση: κάθε φάση συγκρίνεται με τον αγώνα εκείνο.')],
    [swimT_('Αναφορά'), swimT_('ο αγώνας σύγκρισης που διάλεξε ο αναλυτής (π.χ. ένας τελικός), ο ίδιος με το Δ στο βίντεο.')]
  ];
  return list;
}

// ---- PDF v2: οι σελίδες σε γραμμές του φύλλου (κάθε σελίδα ακριβώς μία σελίδα του PDF)

/** Ύψος (px του φύλλου) για lines γραμμές κειμένου μεγέθους size (του layout). */
function swimV2LineH_(size, lines) {
  return Math.ceil((lines || 1) * swimFontSize_(size) * 4 / 3 * SWIM_LINE + 6);
}

/** Το μεγαλύτερο από τα μεγέθη ώστε το κείμενο να χωρά σε μία γραμμή πλάτους width. */
function swimV2FitSize_(text, width, sizes, bold) {
  for (var i = 0; i < sizes.length; i++) {
    if (swimTextLines_(String(text || ''), width - 8, swimFontSize_(sizes[i]) * 4 / 3, bold) <= 1) return sizes[i];
  }
  return sizes[sizes.length - 1];
}

/** Οι ομάδες στηλών για k κάρτες δίπλα-δίπλα (οι 15 στήλες της αναφοράς). */
function swimV2Columns_(k) {
  if (k <= 1) return [[1, 15]];
  if (k === 2) return [[1, 7], [8, 15]];
  if (k === 3) return [[1, 5], [6, 10], [11, 15]];
  if (k === 4) return [[1, 3], [4, 7], [8, 11], [12, 15]];
  if (k === 5) return [[1, 3], [4, 6], [7, 9], [10, 12], [13, 15]];
  return [[1, 2], [3, 4], [5, 6], [7, 9], [10, 12], [13, 15]];
}

/** Τα χρώματα ενός τόνου: κέρδος μπλε, απώλεια πορτοκαλί, αλλιώς ουδέτερα. */
function swimV2ToneColors_(tone) {
  var C = SWIM_V2_COLORS;
  if (tone === 'gain') return { fg: C.gain, bg: C.gainBg, mark: C.gainMark };
  if (tone === 'loss') return { fg: C.loss, bg: C.lossBg, mark: C.lossMark };
  if (tone === 'accent') return { fg: C.accent, bg: C.soft, mark: C.accent };
  return { fg: C.ink, bg: C.card, mark: C.line };
}

/** Οι σελίδες στη σειρά: γραμμές με ύψος, κελιά, ενώσεις, πλαίσια, εικόνες και γραφήματα. */
function SwimV2Pages_(W, H) {
  this.g = new SwimGrid_();
  this.heights = [];
  this.borders = [];
  this.images = [];
  this.charts = [];
  this.W = W;
  this.H = H;
  this.pageFirst = 1;
  this.pages = 0;
  this.over = 0;
}

SwimV2Pages_.prototype.row = function (h) {
  this.heights.push(Math.max(2, Math.ceil(h)));
  return this.heights.length;
};

SwimV2Pages_.prototype.used = function () {
  var s = 0;
  for (var i = this.pageFirst - 1; i < this.heights.length; i++) s += this.heights[i];
  return s;
};

/** Τιμή στις στήλες c1..c2 (ενωμένες), με την ίδια μορφή (φόντο) σε όλες. */
SwimV2Pages_.prototype.cell = function (r, c1, c2, v, fmt) {
  swimQuickSet_(this.g, r, c1, c2, v === null || v === undefined ? '' : v, fmt);
};

/** Φόντο στις στήλες c1..c2 μιας γραμμής χωρίς ένωση. */
SwimV2Pages_.prototype.fill = function (r, c1, c2, bg) {
  for (var c = c1; c <= c2; c++) this.g.set(r, c, '', { bg: bg });
};

/** Γραμμή πλαισίου: sides 'outline', 'top', 'bottom', 'left'· style 'solid' | 'thick'. */
SwimV2Pages_.prototype.border = function (r1, c1, r2, c2, color, style, sides) {
  this.borders.push({ r1: r1, c1: c1, r2: r2, c2: c2, color: color, style: style || 'solid', sides: sides || 'outline' });
};

/** Κενή γραμμή (με φόντο όπου δίνεται). */
SwimV2Pages_.prototype.gap = function (h, bg) {
  var r = this.row(h);
  if (bg) this.fill(r, 1, this.W, bg);
  return r;
};

/** Το τέλος μιας σελίδας: κενό ως το κάτω μέρος και η γραμμή του υποσέλιδου. */
SwimV2Pages_.prototype.end = function (left, right) {
  var C = SWIM_V2_COLORS, footer = 30;
  var rest = this.H - SWIM_QUICK_SLACK - this.used() - footer;
  if (rest < 0) { this.over = Math.max(this.over, -rest); rest = 0; }
  if (rest >= 1) this.row(rest);
  var f = this.row(footer);
  this.cell(f, 1, 7, left, { size: 9.5, color: C.dim, fmt: '@' });
  this.cell(f, 8, this.W, right, { size: 9.5, color: C.dim, align: 'right', fmt: '@' });
  this.border(f, 1, f, this.W, C.line, 'solid', 'top');
  this.pageFirst = this.heights.length + 1;
  this.pages++;
};

/** Τίτλος ενότητας (h2) σε όλο το πλάτος, με υπόμνημα δεξιά [{ text, color }]. */
function swimV2Heading_(pg, text, size, legend) {
  var C = SWIM_V2_COLORS, W = pg.W;
  var r = pg.row(swimV2LineH_(size, 1) + 4);
  var end = legend && legend.length ? W - 2 * legend.length : W;
  pg.cell(r, 1, end, text, { bold: true, size: size, color: C.ink, fmt: '@', valign: 'bottom' });
  (legend || []).forEach(function (l, i) {
    var c1 = end + 1 + 2 * i;
    pg.cell(r, c1, c1 + 1, l.text, { bold: true, size: 10, color: l.color, align: 'right', fmt: '@', valign: 'bottom' });
  });
  return r;
}

/** Κείμενο σε όλο το πλάτος (με αναδίπλωση): η γραμμή του. */
function swimV2Text_(pg, text, size, color, c1, c2, extra) {
  if (!text) return null;
  var a = c1 || 1, b = c2 || pg.W;
  var r = pg.row(swimTextHeight_(text, swimQuickWidth_(a, b), size, false) + (extra || 0));
  pg.cell(r, a, b, text, { size: size, color: color || SWIM_V2_COLORS.text, wrap: true, fmt: '@', valign: 'top' });
  return r;
}

/** Η κεφαλίδα των σελίδων 2 και 3: αθλητής · αγώνισμα, ο τίτλος της σελίδας, η ημερομηνία. */
function swimV2PageHeader_(pg, d, title) {
  var C = SWIM_V2_COLORS, W = pg.W;
  var r1 = pg.row(swimV2LineH_(12, 1));
  pg.cell(r1, 1, 11, d.head.short, { size: 12, color: C.text, fmt: '@', valign: 'bottom' });
  pg.cell(r1, 12, W, d.head.date, { size: 12, color: C.text, align: 'right', fmt: '@', valign: 'bottom' });
  var r2 = pg.row(swimV2LineH_(25, 1));
  pg.cell(r2, 1, W, title, { bold: true, size: 25, color: C.ink, fmt: '@' });
  pg.gap(5, C.accent);
}

// ---------------------------------------------------------------------------------------------
// Σελίδα 1: ο αγώνας με μια ματιά
// ---------------------------------------------------------------------------------------------

function swimV2Page1_(pg, d, lv) {
  var C = SWIM_V2_COLORS, W = pg.W, U = d.U, T = swimFormatTime_;

  // Η κεφαλίδα: ανάλυση αγώνα, ο αθλητής, το αγώνισμα· δεξιά η διοργάνωση, ο τόπος και η ημερομηνία, ο σύλλογος.
  var r = pg.row(swimV2LineH_(12, 1));
  pg.cell(r, 1, 9, swimT_('ΑΝΑΛΥΣΗ ΑΓΩΝΑ'), { bold: true, size: 11, color: C.accent, fmt: '@', valign: 'bottom' });
  pg.cell(r, 10, W, d.head.competition, { bold: true, size: 12, color: C.ink, align: 'right', fmt: '@', valign: 'bottom' });
  var nameSize = swimV2FitSize_(d.head.athlete, swimQuickWidth_(1, 10), [32, 28, 24, 20, 17], true);
  r = pg.row(swimV2LineH_(nameSize, 1) + 2);
  pg.cell(r, 1, 10, d.head.athlete, { bold: true, size: nameSize, color: C.ink, fmt: '@' });
  pg.cell(r, 11, W, d.head.where, { size: 12, color: C.text, align: 'right', fmt: '@', valign: 'bottom' });
  var eventSize = swimV2FitSize_(d.head.event, swimQuickWidth_(1, 10), [15, 13, 11.5], false);
  r = pg.row(swimV2LineH_(eventSize, 1) + 2);
  pg.cell(r, 1, 10, d.head.event, { size: eventSize, color: C.text, fmt: '@', valign: 'top' });
  pg.cell(r, 11, W, d.head.club, { size: 12, color: C.text, align: 'right', fmt: '@', valign: 'top', wrap: true });
  pg.gap(5, C.accent);
  pg.gap(lv.gap);

  // Τα τέσσερα πλακίδια: τελικός χρόνος, ρεκόρ, αναφορά, μισά.
  var pbTone = d.pb && !d.dq ? swimV2Tone_(d.pb.delta) : null, refTone = d.ref && !d.dq ? swimV2Tone_(d.ref.delta) : null;
  var pbSub = !d.pb ? swimT_('Χωρίς προηγούμενο αγώνα στο αγώνισμα')
    : (d.pb.delta !== null && d.pb.delta < -0.005 && !d.dq ? swimTF_('Νέο ατομικό ρεκόρ · πριν {0}', T(d.pb.time))
      : [swimTF_('Ρεκόρ {0}', T(d.pb.time)), d.pb.date].filter(function (v) { return v; }).join(' · '));
  var refSub = !d.ref ? swimT_('Χωρίς αναφορά στον αγώνα') : [d.ref.name, d.ref.time !== null ? T(d.ref.time) : ''].filter(function (v) { return v; }).join(' · ');
  var half = d.halves ? String(d.halves.at) : '';
  var tiles = [
    { cap: swimT_('Τελικός χρόνος'), val: d.dq ? 'DQ' : (d.ft !== null ? T(d.ft) : '–'), size: 32,
      sub: d.avgVel !== null && !d.dq ? swimTF_('μέση ταχύτητα {0} μ./δλ.', swimV2F_(d.avgVel, 2)) : '', tone: null, color: C.ink },
    { cap: swimT_('Σε σχέση με το ρεκόρ'), val: d.pb && d.pb.delta !== null && !d.dq ? swimV2Signed_(d.pb.delta) : '–', size: 32, sub: pbSub, tone: pbTone },
    { cap: swimT_('Σε σχέση με την αναφορά'), val: d.ref && d.ref.delta !== null && !d.dq ? swimV2Signed_(d.ref.delta) : '–', size: 32, sub: refSub, tone: refTone },
    d.halves
      ? { cap: swimTF_('1ο / 2ο {0}{1}', half, U), val: T(d.halves.first) + ' / ' + T(d.halves.second), size: 22,
        sub: d.halves.second >= d.halves.first ? swimTF_('2ο {0} πιο αργό κατά {1}', half, swimV2F_(d.halves.second - d.halves.first, 2))
          : swimTF_('2ο {0} πιο γρήγορο κατά {1}', half, swimV2F_(d.halves.first - d.halves.second, 2)), tone: null, color: C.ink }
      : { cap: swimT_('Χεριές'), val: d.strokes !== null ? swimV2F_(d.strokes, d.strokes % 1 ? 1 : 0) : '–', size: 32,
        sub: d.sr !== null ? swimTF_('συχνότητα {0} κύκλοι/λεπτό', swimV2F_(d.sr, 1)) : '', tone: null, color: C.ink }
  ];
  var cols = swimV2Columns_(4);
  var subLines = 1;
  tiles.forEach(function (t, i) {
    subLines = Math.max(subLines, swimTextLines_(t.sub || ' ', swimQuickWidth_(cols[i][0], cols[i][1]) - 20, swimFontSize_(11) * 4 / 3, false));
  });
  var t1 = pg.row(swimV2LineH_(11, 1) + 6), t2 = pg.row(swimV2LineH_(32, 1)), t3 = pg.row(swimV2LineH_(11, Math.min(2, subLines)) + 6);
  tiles.forEach(function (t, i) {
    var tc = swimV2ToneColors_(t.tone), c1 = cols[i][0], c2 = cols[i][1];
    var bg = t.tone ? tc.bg : C.card, fg = t.color || (t.tone ? tc.fg : C.ink);
    pg.cell(t1, c1, c2, t.cap, { bold: true, size: 11, color: C.dim, bg: bg, fmt: '@', valign: 'bottom' });
    pg.cell(t2, c1, c2, t.val, { bold: true, size: t.size, color: fg, bg: bg, fmt: '@' });
    pg.cell(t3, c1, c2, t.sub, { size: 11, color: t.tone && i > 0 ? tc.fg : C.text, bold: !!(t.tone && i === 1 && d.pb && d.pb.delta < -0.005),
      bg: bg, wrap: true, fmt: '@', valign: 'top' });
    if (i > 0) pg.border(t1, c1, t3, c1, C.white, 'thick', 'left');
  });
  pg.gap(lv.gap);

  // Πού κερδήθηκε και πού χάθηκε χρόνος: οι φάσεις.
  var cmp = d.has.pb || d.has.ref;
  swimV2Heading_(pg, swimT_('Πού κερδήθηκε και πού χάθηκε χρόνος'), 18, cmp
    ? [{ text: swimT_('↓ πιο γρήγορα'), color: C.gain }, { text: swimT_('↑ πιο αργά'), color: C.loss }] : []);
  pg.gap(6);
  var cards = d.cards, cc = swimV2Columns_(cards.length);
  var m0 = pg.row(5), p1 = pg.row(swimV2LineH_(13, 1) + 4), p2 = pg.row(swimV2LineH_(10.5, 1)), p3 = pg.row(swimV2LineH_(22, 1));
  var p4 = d.has.pb ? pg.row(swimV2LineH_(12, 1)) : null, p5 = d.has.ref ? pg.row(swimV2LineH_(12, 1)) : null;
  var p6 = pg.row(6);
  cards.forEach(function (p, i) {
    var tone = d.has.pb ? swimV2Tone_(p.dPb) : swimV2Tone_(p.dRef);
    var tc = swimV2ToneColors_(tone), c1 = cc[i][0], c2 = cc[i][1], bg = tone ? tc.bg : C.card;
    pg.fill(m0, c1, c2, tone ? tc.mark : C.line);
    pg.cell(p1, c1, c2, swimV2PhaseName_(p, U), { bold: true, size: 13, color: C.ink, bg: bg, fmt: '@', valign: 'bottom' });
    pg.cell(p2, c1, c2, swimV2PhaseRange_(p, U, d), { size: 10.5, color: C.dim, bg: bg, fmt: '@' });
    pg.cell(p3, c1, c2, p.t !== null ? T(p.t) : '–', { bold: true, size: 22, color: C.ink, bg: bg, fmt: '@' });
    if (p4) pg.cell(p4, c1, c2, p.dPb !== null ? swimTF_('Ρεκόρ {0}', swimV2Delta_(p.dPb)) : swimT_('Ρεκόρ –'),
      { bold: true, size: 12, color: swimV2ToneColors_(swimV2Tone_(p.dPb)).fg, bg: bg, fmt: '@' });
    if (p5) pg.cell(p5, c1, c2, p.dRef !== null ? swimTF_('Αναφορά {0}', swimV2Delta_(p.dRef)) : swimT_('Αναφορά –'),
      { bold: true, size: 12, color: swimV2ToneColors_(swimV2Tone_(p.dRef)).fg, bg: bg, fmt: '@' });
    pg.fill(p6, c1, c2, bg);
    if (i > 0) pg.border(m0, c1, p6, c1, C.white, 'thick', 'left');
  });
  var note = [swimT_('Οι φάσεις αθροίζουν τον τελικό χρόνο.')];
  if (cmp) {
    var with1 = [];
    if (d.pb) with1.push(swimTF_('το ρεκόρ ({0})', [T(d.pb.time), d.pb.date].filter(function (v) { return v; }).join(', ')));
    if (d.ref) with1.push(swimTF_('την αναφορά ({0})', d.ref.name));
    note.push(swimTF_('Διαφορές σε δευτερόλεπτα (↓ κέρδος, ↑ απώλεια) σε σχέση με {0}.', with1.join(swimT_(' και '))));
  }
  if (d.phases.length > cards.length) note.push(swimT_('Κάθε στροφή χωριστά στη σελίδα 2.'));
  pg.gap(4);
  swimV2Text_(pg, note.join(' '), 10.5, C.dim);
  pg.gap(lv.gap);

  // Τα τρία σημεία του αγώνα.
  if (d.points.length) {
    swimV2Heading_(pg, d.points.length === 3 ? swimT_('Τα τρία σημεία του αγώνα') : swimT_('Τα σημεία του αγώνα'), 18);
    pg.gap(6);
    d.points.forEach(function (p, i) {
      var tc = swimV2ToneColors_(p.tone);
      var h1 = swimTextHeight_(p.title, swimQuickWidth_(2, W) - 10, 14, true);
      var h2 = p.text ? swimTextHeight_(p.text, swimQuickWidth_(2, W) - 10, lv.pointSize, false) : 0;
      var a = pg.row(h1 + 6), b = p.text ? pg.row(h2 + 4) : null;
      pg.cell(a, 1, 1, String(i + 1), { bold: true, size: 22, color: tc.mark === C.line ? C.accent : tc.mark, bg: C.soft, align: 'center', fmt: '@' });
      if (b) { pg.g.merge(a, 1, b, 1); pg.g.set(b, 1, '', { bg: C.soft }); }
      pg.cell(a, 2, W, p.title, { bold: true, size: 14, color: C.ink, bg: C.soft, wrap: true, fmt: '@', valign: 'bottom' });
      if (b) pg.cell(b, 2, W, p.text, { size: lv.pointSize, color: C.text, bg: C.soft, wrap: true, fmt: '@', valign: 'top' });
      pg.gap(i < d.points.length - 1 ? 8 : 2);
    });
    pg.gap(lv.gap);
  }

  // Ανά 50 (ή 100).
  var per = d.per;
  if (per.rows.length && lv.per) {
    var step = lv.per === 100 && per.step === 50 ? swimV2Merge_(per, 100) : (lv.per === 200 ? swimV2Merge_(per, 200) : per);
    swimV2Heading_(pg, swimTF_('Ανά {0}{1}', step.step, U), 18);
    pg.gap(4);
    var head = pg.row(swimV2LineH_(10.5, 2));
    var tcols = [[1, 1, ''], [2, 3, swimT_('Χρόνος')], [4, 5, swimT_('Με το ρεκόρ')], [6, 7, swimT_('Με την αναφορά')],
      [8, 9, swimT_('Συχνότητα (κύκλοι/λεπτό)')], [10, 12, swimT_('Μήκος χεριάς (μ.)')], [13, 15, swimT_('ΔΑΚ')]];
    tcols.forEach(function (c) {
      pg.cell(head, c[0], c[1], c[2], { bold: true, size: 10.5, color: C.dim, align: c[0] === 1 ? 'left' : 'right', wrap: true, fmt: '@', valign: 'bottom' });
    });
    pg.border(head, 1, head, W, C.ink, 'solid', 'top');
    pg.border(head, 1, head, W, C.line, 'solid', 'bottom');
    var rowH = swimV2LineH_(lv.tableSize, 1) + 2;
    step.rows.forEach(function (x) {
      var rr = pg.row(rowH);
      pg.cell(rr, 1, 1, x.label, { bold: true, size: lv.tableSize, color: C.ink, fmt: '@' });
      pg.cell(rr, 2, 3, x.t !== null ? T(x.t) : '–', { bold: true, size: lv.tableSize, color: C.ink, align: 'right', fmt: '@' });
      pg.cell(rr, 4, 5, swimV2Delta_(x.dPb) || '–', { bold: x.dPb !== null, size: lv.tableSize, color: swimV2ToneColors_(swimV2Tone_(x.dPb)).fg, align: 'right', fmt: '@' });
      pg.cell(rr, 6, 7, swimV2Delta_(x.dRef) || '–', { bold: x.dRef !== null, size: lv.tableSize, color: swimV2ToneColors_(swimV2Tone_(x.dRef)).fg, align: 'right', fmt: '@' });
      pg.cell(rr, 8, 9, swimV2F_(x.sr, 1) || '–', { size: lv.tableSize, color: C.ink, align: 'right', fmt: '@' });
      pg.cell(rr, 10, 12, swimV2F_(x.dps, 2) || '–', { size: lv.tableSize, color: C.ink, align: 'right', fmt: '@' });
      pg.cell(rr, 13, 15, swimV2F_(x.dak, 2) || '–', { size: lv.tableSize, color: C.ink, align: 'right', fmt: '@' });
      pg.border(rr, 1, rr, W, C.light, 'solid', 'bottom');
    });
    pg.gap(4);
    swimV2Text_(pg, swimV2M_(d, swimTF_('ΔΑΚ: χεριές και δευτερόλεπτα από τα 15{0} ως τον τοίχο, ανά 10μ.· όσο μικρότερος, τόσο πιο αποδοτικό το κολύμπι.', U)), 10.5, C.dim);
  }
  pg.end(swimTF_('Swim Analysis {0} · Kinovea', SWIM_VERSION), swimT_('Συνέχεια: εκκίνηση, στροφές, τερματισμός'));
}

/** Οι γραμμές ανά 50 ενωμένες ανά step (100 ή 200): χρόνοι και διαφορές αθροίζονται, συχνότητα, μήκος χεριάς και ΔΑΚ κατά μέσο όρο. */
function swimV2Merge_(per, step) {
  var out = [], rows = per.rows, k = Math.round(step / per.step);
  for (var i = 0; i < rows.length; i += k) {
    // 2.15.0: και το τελευταίο κομμάτι όταν δεν είναι ολόκληρο (1500 ανά 200: τα 1400–1500 έλειπαν).
    var part = rows.slice(i, i + k);
    var sum = function (key) {
      for (var j = 0; j < part.length; j++) if (part[j][key] === null || part[j][key] === undefined) return null;
      return part.reduce(function (a, x) { return a + x[key]; }, 0);
    };
    var mean = function (key) { return swimV2Mean_(part.map(function (x) { return x[key]; })); };
    var U = part[0].label.replace(/^[\d–]+/, '');
    out.push({ from: part[0].from, to: part[part.length - 1].to, label: part[0].from + '–' + part[part.length - 1].to + U,
      t: sum('t'), dPb: sum('dPb'), dRef: sum('dRef'), sr: mean('sr'), dps: mean('dps'), dak: mean('dak') });
  }
  return { step: step, rows: out };
}

// ---------------------------------------------------------------------------------------------
// Σελίδα 2: εκκίνηση, στροφές, τερματισμός
// ---------------------------------------------------------------------------------------------

/**
 * Μια κάρτα: τίτλος με την τιμή της φάσης και τις διαφορές της, οι στιγμές της στη σειρά (προαιρετικά), ο πίνακας αγώνας /
 * ρεκόρ / αναφορά και δίπλα του το «τι σημαίνει».
 */
function swimV2Card_(pg, d, spec, lv) {
  var C = SWIM_V2_COLORS, W = pg.W;
  var first = pg.row(8);
  // Τίτλος, υπότιτλος, τιμή, διαφορές.
  var a = pg.row(swimV2LineH_(18, 1)), b = pg.row(swimV2LineH_(11, 1) + 2);
  pg.cell(a, 1, 8, spec.title, { bold: true, size: 18, color: C.ink, fmt: '@', valign: 'bottom' });
  pg.cell(b, 1, 8, spec.sub || '', { size: 11, color: C.dim, fmt: '@', valign: 'top' });
  pg.cell(a, 9, 11, spec.value || '', { bold: true, size: 22, color: C.ink, align: 'right', fmt: '@' });
  pg.g.merge(a, 9, b, 11);
  [a, b].forEach(function (rr, i) {
    var chip = (spec.chips || [])[i];
    if (!chip || !chip.text) { pg.cell(rr, 12, W, '', {}); return; }
    var tc = swimV2ToneColors_(chip.tone);
    pg.cell(rr, 12, W, chip.text, { bold: true, size: 11, color: tc.fg, bg: chip.tone ? tc.bg : C.card, align: 'center', fmt: '@' });
    pg.border(rr, 12, rr, W, C.white, 'thick', 'bottom');
  });
  // Οι στιγμές της φάσης.
  if (spec.steps && spec.steps.length && lv.steps) {
    pg.gap(6);
    var groups = swimV2Columns_(spec.steps.length);
    var s1 = pg.row(swimV2LineH_(10.5, 1)), bar = pg.row(4), s2 = pg.row(swimV2LineH_(14, 1));
    var subLines = 1;
    spec.steps.forEach(function (s, i) {
      subLines = Math.max(subLines, swimTextLines_(s.sub || ' ', swimQuickWidth_(groups[i][0], groups[i][1]) - 10, swimFontSize_(10.5) * 4 / 3, false));
    });
    var s3 = pg.row(swimV2LineH_(10.5, Math.min(2, subLines)));
    pg.fill(bar, 1, W, C.accent);
    spec.steps.forEach(function (s, i) {
      var c1 = groups[i][0], c2 = groups[i][1];
      pg.cell(s1, c1, c2, s.label, { size: 10.5, color: C.dim, fmt: '@', valign: 'bottom' });
      pg.cell(s2, c1, c2, s.value || '–', { bold: true, size: 14, color: s.tone ? swimV2ToneColors_(s.tone).fg : C.ink, fmt: '@' });
      pg.cell(s3, c1, c2, s.sub || '', { size: 10.5, color: C.dim, wrap: true, fmt: '@', valign: 'top' });
      if (i > 0) pg.border(bar, c1, bar, c1, C.white, 'thick', 'left');
    });
  }
  pg.gap(8);
  // Ο πίνακας και το «τι σημαίνει».
  var t = spec.table, m = spec.meaning, tableEnd = t.wide ? W : 8;
  var head = pg.row(swimV2LineH_(10, 1));
  t.cols.forEach(function (c) {
    pg.cell(head, c[0], c[1], c[2], { bold: true, size: 10, color: C.dim, align: c[0] === 1 ? 'left' : 'right', wrap: true, fmt: '@', valign: 'bottom' });
  });
  pg.border(head, 1, head, tableEnd, C.ink, 'solid', 'top');
  var rows = [];
  t.rows.forEach(function (x) {
    var labelW = swimQuickWidth_(t.cols[0][0], t.cols[0][1]);
    var rr = pg.row(Math.max(swimV2LineH_(lv.tableSize, 1), swimTextHeight_(String(x.v[0] || ''), labelW - 6, lv.tableSize, !!x.bold)));
    rows.push(rr);
    t.cols.forEach(function (c, j) {
      var v = x.v[j], tone = (x.tones || [])[j];
      pg.cell(rr, c[0], c[1], v === null || v === undefined || v === '' ? (j === 0 ? '' : '–') : v,
        { bold: !!x.bold || j === 0 && !!x.bold || !!tone, size: lv.tableSize, color: tone ? swimV2ToneColors_(tone).fg : C.ink,
          align: j === 0 ? 'left' : 'right', fmt: '@', wrap: j === 0 });
    });
    pg.border(rr, 1, rr, tableEnd, C.light, 'solid', 'bottom');
  });
  if (!t.wide && m && m.text) {
    // Το πλαίσιο δίπλα στον πίνακα: ο τίτλος στη γραμμή της κεφαλίδας, το κείμενο στις γραμμές του πίνακα (αν θέλει περισσότερο
    // ύψος, μεγαλώνουν οι γραμμές του πίνακα).
    var tc = swimV2ToneColors_(m.tone), bg = m.tone ? tc.bg : C.soft;
    pg.cell(head, 9, W, m.title, { bold: true, size: 10.5, color: m.tone ? tc.fg : C.accent, bg: bg, fmt: '@', valign: 'bottom' });
    var need = swimTextHeight_(m.text, swimQuickWidth_(9, W) - 10, lv.meaningSize, false) + 6;
    var have = rows.reduce(function (s, rr) { return s + pg.heights[rr - 1]; }, 0);
    if (need > have && rows.length) {
      var extra = Math.ceil((need - have) / rows.length);
      rows.forEach(function (rr) { pg.heights[rr - 1] += extra; });
    }
    pg.cell(rows[0], 9, W, m.text, { size: lv.meaningSize, color: C.ink, bg: bg, wrap: true, fmt: '@', valign: 'top' });
    if (rows.length > 1) {
      pg.g.merge(rows[0], 9, rows[rows.length - 1], W);
      for (var rr2 = rows[0] + 1; rr2 <= rows[rows.length - 1]; rr2++) pg.fill(rr2, 9, W, bg);
    }
    pg.border(head, 9, head, 9, C.white, 'thick', 'left');
  } else if (m && m.text) {
    pg.gap(6);
    var tc2 = swimV2ToneColors_(m.tone), bg2 = m.tone ? tc2.bg : C.soft;
    var mt = pg.row(swimV2LineH_(10.5, 1));
    pg.cell(mt, 1, W, m.title, { bold: true, size: 10.5, color: m.tone ? tc2.fg : C.accent, bg: bg2, fmt: '@', valign: 'bottom' });
    var mr = pg.row(swimTextHeight_(m.text, swimQuickWidth_(1, W) - 10, lv.meaningSize, false) + 4);
    pg.cell(mr, 1, W, m.text, { size: lv.meaningSize, color: C.ink, bg: bg2, wrap: true, fmt: '@', valign: 'top' });
  }
  var last = pg.row(8);
  pg.border(first, 1, last, W, spec.highlight ? C.gainMark : C.line, spec.highlight ? 'thick' : 'solid', 'outline');
}

/** Οι διαφορές μιας φάσης ως ετικέτες: «↓ 0.08 από το ρεκόρ», «↑ 0.21 από την αναφορά». */
function swimV2Chips_(dPb, dRef) {
  var out = [];
  if (dPb !== null && dPb !== undefined) out.push({ text: swimTF_('{0} από το ρεκόρ', swimV2Delta_(dPb)), tone: swimV2Tone_(dPb) });
  if (dRef !== null && dRef !== undefined) out.push({ text: swimTF_('{0} από την αναφορά', swimV2Delta_(dRef)), tone: swimV2Tone_(dRef) });
  return out;
}

/** Οι στήλες του πίνακα μιας κάρτας: δείκτης, αγώνας, ρεκόρ, Δ, αναφορά, Δ. */
function swimV2CardCols_() {
  return [[1, 3, ''], [4, 4, swimT_('Αγώνας')], [5, 5, swimT_('Ρεκόρ')], [6, 6, 'Δ'], [7, 7, swimT_('Αναφορά')], [8, 8, 'Δ']];
}

/** Μια γραμμή του πίνακα μιας κάρτας: τιμή του αγώνα, του ρεκόρ και της αναφοράς με τις διαφορές (χρόνοι: τόνος· άλλα: όχι). */
function swimV2CardRow_(label, own, pb, ref, digits, time, bold, unit) {
  var f = function (v) {
    if (v === null || v === undefined || !isFinite(v)) return '';
    return time && v >= 60 ? swimFormatTime_(v) : swimV2F_(v, digits) + (unit || '');
  };
  var dPb = swimV2Sub_(own, pb), dRef = swimV2Sub_(own, ref);
  var delta = function (v) {
    if (v === null) return '';
    if (time) return swimV2Delta_(v);
    var a = Math.round(Math.abs(v) * Math.pow(10, digits)) / Math.pow(10, digits);
    return (a === 0 ? '±' : (v > 0 ? '+' : '−')) + a.toFixed(digits) + (unit || '');
  };
  return { v: [label, f(own), f(pb), delta(dPb), f(ref), delta(dRef)],
    tones: [null, null, null, time ? swimV2Tone_(dPb) : null, null, time ? swimV2Tone_(dRef) : null], bold: !!bold };
}

function swimV2Page2_(pg, d, lv) {
  var U = d.U, T = swimFormatTime_;
  swimV2PageHeader_(pg, d, swimT_('Εκκίνηση, στροφές, τερματισμός'));
  pg.gap(lv.gap);

  // Εκκίνηση.
  var s = d.start;
  var startMeaning = swimV2StartMeaning_(d);
  swimV2Card_(pg, d, {
    title: swimT_('Εκκίνηση'), sub: swimV2M_(d, swimTF_('από το σήμα έως τα 15{0}', U)), value: s.t15 !== null ? T(s.t15) : '–',
    chips: swimV2Chips_(s.d15Pb, s.d15Ref),
    steps: [
      { label: swimT_('Σήμα'), value: '0.00', sub: swimT_('ήχος εκκίνησης') },
      { label: swimT_('Αντίδραση'), value: swimV2F_(s.reaction, 2), sub: s.pbReaction !== null ? swimTF_('ρεκόρ {0}', swimV2F_(s.pbReaction, 2)) : '' },
      { label: s.entryHead ? swimT_('Είσοδος κεφαλιού') : swimT_('Είσοδος'), value: swimV2F_(s.entry, 2), sub: s.entryDist !== null ? swimTF_('στα {0}{1}', swimV2F_(s.entryDist, 1), U) : '' },
      { label: swimT_('Υποβρύχια'), value: s.kicks !== null ? swimTF_('{0} δελφινισμοί', s.kicks) : '', sub: s.pbKicks !== null ? swimTF_('ρεκόρ {0}', s.pbKicks) : '' },
      { label: swimT_('Έξοδος'), value: swimV2F_(s.breakout, 2), sub: s.breakoutDist !== null ? swimTF_('στα {0}{1}', swimV2F_(s.breakoutDist, 1), U) : '' },
      { label: '15' + U, value: s.t15 !== null ? T(s.t15) : '', sub: s.pb15 !== null ? swimTF_('ρεκόρ {0}', T(s.pb15)) : '' }
    ],
    table: { cols: swimV2CardCols_(), rows: [
      swimV2CardRow_(swimT_('Αντίδραση (δλ.)'), s.reaction, s.pbReaction, null, 2, false),
      swimV2CardRow_(swimTF_('Έξοδος ({0})', U), s.breakoutDist, s.pbBreakoutDist, null, 1, false),
      swimV2CardRow_(swimT_('Δελφινισμοί'), s.kicks, s.pbKicks, null, 0, false),
      swimV2CardRow_(swimV2M_(d, swimTF_('Χρόνος 15{0}', U)), s.t15, s.pb15, s.ref15, 2, true, true)
    ] },
    meaning: startMeaning, highlight: false
  }, lv);
  pg.gap(lv.gap);

  // Στροφές: μία κάρτα όταν είναι μία, αλλιώς ένας πίνακας (έως 8 στροφές μία-μία, αλλιώς μέσος όρος, η πιο γρήγορη, η πιο αργή).
  var turns = d.turns.filter(function (t) { return t.tWall !== null || t.inOut !== null; });
  if (turns.length === 1) {
    var t = turns[0], pt = t.pb || {}, rt = t.ref || {};
    swimV2Card_(pg, d, {
      title: swimTF_('Στροφή στα {0}{1}', t.wall, U), sub: swimV2M_(d, swimTF_('από 5{0} πριν έως 15{0} μετά τον τοίχο', U)),
      value: t.inOut !== null ? swimV2F_(t.inOut, 2) : '–', chips: swimV2Chips_(t.dPb, t.dRef),
      steps: [
        { label: (t.wall - 5) + U, value: t.tWall !== null && t.in5 !== null ? T(t.tWall - t.in5) : '', sub: swimTF_('5{0} πριν τον τοίχο', U) },
        { label: swimT_('Τοίχος'), value: t.tWall !== null ? T(t.tWall) : '', sub: t.in5 !== null ? swimTF_('τα 5{0} σε {1}', U, swimV2F_(t.in5, 2)) : '' },
        { label: swimT_('Χρόνος στροφής'), value: t.turnTime !== null ? swimTF_('{0} δλ.', swimV2F_(t.turnTime, 2)) : '', sub: pt.turnTime !== null && pt.turnTime !== undefined ? swimTF_('ρεκόρ {0}', swimV2F_(pt.turnTime, 2)) : '' },
        { label: swimT_('Υποβρύχια'), value: t.kicks !== null ? swimTF_('{0} δελφινισμοί', t.kicks) : '', sub: pt.kicks !== null && pt.kicks !== undefined ? swimTF_('ρεκόρ {0}', pt.kicks) : '' },
        { label: swimT_('Έξοδος'), value: t.breakout !== null ? T(t.breakout) : '', sub: t.breakoutDist !== null ? swimTF_('στα {0}{1}', swimV2F_(t.breakoutDist, 1), U) : '' },
        { label: (d.m15race ? swimDLabel_(d.m15race, t.wall + 15) : (t.wall + 15)) + U, value: t.tWall !== null && t.out15 !== null ? T(t.tWall + t.out15) : '', sub: t.out15 !== null ? swimV2M_(d, swimTF_('τα 15{0} σε {1}', U, swimV2F_(t.out15, 2))) : '' }
      ],
      table: { cols: swimV2CardCols_(), rows: [
        swimV2CardRow_(swimTF_('Τα 5{0} ως τον τοίχο', U), t.in5, pt.in5, rt.in5, 2, true),
        swimV2CardRow_(swimT_('Χρόνος στροφής (δλ.)'), t.turnTime, pt.turnTime, null, 2, false),
        swimV2CardRow_(swimTF_('Έξοδος ({0})', U), t.breakoutDist, pt.breakoutDist, null, 1, false),
        swimV2CardRow_(swimV2M_(d, swimTF_('Τα 15{0} μετά τον τοίχο', U)), t.out15, pt.out15, rt.out15, 2, true),
        swimV2CardRow_(swimV2M_(d, swimTF_('Στροφή −5/+15{0}', U)), t.inOut, pt.inOut, rt.inOut, 2, true, true)
      ] },
      meaning: swimV2TurnMeaning_(d, turns), highlight: swimV2BestPhase_(d) === 'turn' + t.wall
    }, lv);
    pg.gap(lv.gap);
  } else if (turns.length > 1) {
    var timed = turns.filter(function (x) { return x.inOut !== null; });
    var avg = timed.length ? timed.reduce(function (s1, x) { return s1 + x.inOut; }, 0) / timed.length : null;
    var sumD = function (key) {
      var v = turns.filter(function (x) { return x[key] !== null && x[key] !== undefined; });
      return v.length === turns.length ? v.reduce(function (s1, x) { return s1 + x[key]; }, 0) : null;
    };
    var list = turns;
    if (turns.length > lv.turnRows && timed.length >= 2) {
      var fast = timed.reduce(function (a, x) { return x.inOut < a.inOut ? x : a; });
      var slow = timed.reduce(function (a, x) { return x.inOut > a.inOut ? x : a; });
      list = [fast, slow];
    }
    var cols = [[1, 1, swimT_('Τοίχος')], [2, 3, swimTF_('5{0} → τοίχος', U)], [4, 5, swimT_('Χρόνος στροφής')], [6, 6, swimT_('Δελφ.')],
      [7, 8, swimTF_('Έξοδος ({0})', U)], [9, 10, swimV2M_(d, swimTF_('15{0} μετά', U))], [11, 12, swimV2M_(d, '−5/+15')], [13, 13, swimT_('Ρεκόρ')], [14, 15, swimT_('Αναφορά')]];
    var rows = list.map(function (x, i) {
      var label = x.wall + U + (list !== turns ? (i === 0 ? swimT_(' (η πιο γρήγορη)') : swimT_(' (η πιο αργή)')) : '');
      return { v: [label, swimV2F_(x.in5, 2), swimV2F_(x.turnTime, 2), x.kicks !== null ? String(x.kicks) : '', swimV2F_(x.breakoutDist, 1),
        swimV2F_(x.out15, 2), swimV2F_(x.inOut, 2), swimV2Delta_(x.dPb), swimV2Delta_(x.dRef)],
        tones: [null, null, null, null, null, null, null, swimV2Tone_(x.dPb), swimV2Tone_(x.dRef)], bold: false };
    });
    if (avg !== null) rows.push({ v: [swimT_('Μέσος όρος'), '', '', '', '', '', swimV2F_(avg, 2), '', ''], tones: [], bold: true });
    swimV2Card_(pg, d, {
      title: swimTF_('Στροφές ({0})', turns.length), sub: swimV2M_(d, swimTF_('από 5{0} πριν έως 15{0} μετά κάθε τοίχο', U)),
      value: avg !== null ? swimV2F_(avg, 2) : '–', chips: swimV2Chips_(sumD('dPb'), sumD('dRef')), steps: null,
      table: { wide: true, cols: cols, rows: rows }, meaning: swimV2TurnMeaning_(d, turns), highlight: false
    }, lv);
    pg.gap(lv.gap);
  }

  // Τερματισμός.
  var f = d.finish, D = d.distance;
  swimV2Card_(pg, d, {
    title: swimT_('Τερματισμός'), sub: swimTF_('τα τελευταία 5{0}', U), value: f.last5 !== null ? swimV2F_(f.last5, 2) : '–',
    chips: swimV2Chips_(swimV2Sub_(f.last5, f.pbLast5), swimV2Sub_(f.last5, f.refLast5)),
    steps: [
      { label: (D - 15) + U, value: f.at15 !== null ? T(f.at15) : '', sub: swimTF_('τελευταία 15{0}', U) },
      { label: (D - 5) + U, value: f.at5 !== null ? T(f.at5) : '', sub: f.last15 !== null && f.last5 !== null ? swimTF_('τα 10{0} σε {1}', U, swimV2F_(f.last15 - f.last5, 2)) : '' },
      { label: swimT_('Τελευταία χεριά'), value: f.lastStroke !== null ? swimTF_('{0} δλ. πριν', swimV2F_(f.lastStroke, 2)) : '',
        sub: f.pbLastStroke !== null ? swimTF_('ρεκόρ {0}', swimV2F_(f.pbLastStroke, 2)) : '' },
      { label: swimT_('Επαφή'), value: f.t !== null ? T(f.t) : '', sub: f.last5 !== null ? swimTF_('τα 5{0} σε {1}', U, swimV2F_(f.last5, 2)) : '' }
    ],
    table: { cols: swimV2CardCols_(), rows: [
      swimV2CardRow_(swimTF_('Τελευταία 15{0}', U), f.last15, f.pbLast15, f.refLast15, 2, true),
      swimV2CardRow_(swimT_('Τελευταία χεριά → τοίχος (δλ.)'), f.lastStroke, f.pbLastStroke, null, 2, false),
      swimV2CardRow_(swimTF_('Τελευταία 5{0}', U), f.last5, f.pbLast5, f.refLast5, 2, true, true)
    ] },
    meaning: swimV2FinishMeaning_(d), highlight: false
  }, lv);
  pg.end(swimTF_('Swim Analysis {0} · Kinovea', SWIM_VERSION), swimT_('Συνέχεια: κολύμβηση, ταχύτητα και χεριές'));
}

/** Η φάση με το μεγαλύτερο κέρδος από το ρεκόρ ('turn50', 'start0'…), για το πλαίσιο της κάρτας της. */
function swimV2BestPhase_(d) {
  if (!d.has.pb) return '';
  var best = d.phases.reduce(function (a, p) { return p.dPb !== null && (a === null || p.dPb < a.dPb) ? p : a; }, null);
  return best && best.dPb < -0.005 ? best.kind + (best.wall || best.from) : '';
}

// ---------------------------------------------------------------------------------------------
// Σελίδα 3: κολύμβηση, ταχύτητα και χεριές
// ---------------------------------------------------------------------------------------------

/** Τα γραφήματα της σελίδας 3 (με τα στοιχεία τους για το Kinovea): ταχύτητα, συχνότητα, μήκος χεριάς. */
function swimV2ChartData_(d, which, width, height) {
  var C = SWIM_V2_COLORS, c = d.clean, U = d.U;
  var src = which === 'speed' ? c.speed : (which === 'sr' ? c.sr : c.dps);
  // Η ταχύτητα χωρίς τίτλο: τον έχει η σελίδα από πάνω.
  var title = which === 'speed' ? ''
    : (which === 'sr' ? swimT_('Συχνότητα χεριών (κύκλοι/λεπτό)') : swimT_('Μήκος χεριάς (μ. ανά χεριά)'));
  var digits = which === 'sr' ? 1 : 2;
  var has = function (list) { return (list || []).some(function (v) { return v !== null && v !== undefined; }); };
  var series = [{ name: swimT_('Αγώνας'), color: C.race, type: 'line', axis: 0, values: src.race,
    texts: src.race.map(function (v) { return v === null || v === undefined ? '' : swimV2F_(v, digits); }), width: 3 }];
  if (has(src.pb)) series.push({ name: swimT_('Ρεκόρ'), color: C.pb, type: 'line', axis: 0, values: src.pb, texts: [], dash: 'dash' });
  if (has(src.ref)) series.push({ name: swimT_('Αναφορά'), color: C.ref, type: 'line', axis: 0, values: src.ref, texts: [], dash: 'dot' });
  // Οι τοίχοι ανάμεσα στα μήκη και τα ονόματα των μηκών (έως 8 μήκη).
  var breaks = [], groups = [];
  for (var i = 1; i < c.lengths.length; i++) if (c.lengths[i] !== c.lengths[i - 1]) breaks.push(i);
  var lens = [];
  c.lengths.forEach(function (L, i) { if (!lens.length || lens[lens.length - 1].L !== L) lens.push({ L: L, from: i, to: i }); else lens[lens.length - 1].to = i; });
  if (lens.length <= 8 && lens.length > 1) {
    lens.forEach(function (x) { groups.push({ from: x.from, to: x.to, text: swimTF_('{0}ο μήκος', x.L + 1) }); });
  }
  var data = {
    key: 'chart-' + swimHash_('v2|' + which), type: 'line', title: title, vTitle: '', v2Title: '', hTitle: '',
    stacked: false, width: width, height: height, colors: series.map(function (s) { return s.color; }),
    categories: c.cats.map(function (x) { return x + U; }), series: series, labelSeries: c.cats.length <= 16 ? [0] : [],
    theme: 'light', breaks: breaks, groups: groups, legend: series.length > 1
  };
  return swimChartHashed_(data);
}

function swimV2Page3_(pg, d, lv, images) {
  var C = SWIM_V2_COLORS, W = pg.W;
  swimV2PageHeader_(pg, d, swimT_('Κολύμβηση: ταχύτητα και χεριές'));
  pg.gap(lv.gap);
  var place = function (data, row, col, x, w, h) {
    var im = images ? images[data.key] : null;
    var item = { key: data.key, data: data, row: row, col: col, offsetX: x, offsetY: 2, width: w, height: h,
      fileId: im && im.hash === data.hash ? im.fileId : '' };
    pg.charts.push(item);
  };
  if (d.clean.cats.length) {
    swimV2Heading_(pg, swimT_('Ταχύτητα καθαρής κολύμβησης (μ./δλ.)'), 18);
    pg.gap(4);
    var full = swimQuickWidth_(1, W) - 4;
    var r1 = pg.row(lv.chartH + 4);
    place(swimV2ChartData_(d, 'speed', full, lv.chartH), r1, 1, 2, full, lv.chartH);
    swimV2Text_(pg, swimV2SpeedText_(d), lv.meaningSize, C.text, 1, W, 2);
    pg.gap(lv.gap);
    swimV2Heading_(pg, swimT_('Πώς βγαίνει η ταχύτητα: συχνότητα × μήκος χεριάς'), 18);
    pg.gap(4);
    var half = swimQuickWidth_(1, 7) - 8, right = swimQuickWidth_(8, W) - 8;
    var r2 = pg.row(lv.chartH2 + 4);
    place(swimV2ChartData_(d, 'sr', half, lv.chartH2), r2, 1, 2, half, lv.chartH2);
    place(swimV2ChartData_(d, 'dps', right, lv.chartH2), r2, 8, 6, right, lv.chartH2);
    swimV2Text_(pg, swimV2StrokeText_(d), lv.meaningSize, C.text, 1, W, 2);
    pg.gap(lv.gap);
  } else {
    swimV2Text_(pg, swimT_('Δεν υπάρχουν ακόμη χρόνοι καθαρής κολύμβησης (π.χ. 25, 35 ή 45μ.) για τα γραφήματα αυτής της σελίδας.'), 13, C.dim);
    pg.gap(lv.gap);
  }

  // Οι όροι με απλά λόγια.
  if (lv.terms) {
    var t0 = pg.row(swimV2LineH_(15, 1) + 6);
    pg.cell(t0, 1, W, swimT_('Οι όροι με απλά λόγια'), { bold: true, size: 15, color: C.ink, bg: C.soft, fmt: '@' });
    var terms = swimV2Terms_(d);
    for (var i = 0; i < terms.length; i += 2) {
      var pair = [terms[i], terms[i + 1]];
      var hh = 0;
      pair.forEach(function (p, j) {
        if (!p) return;
        var w = j === 0 ? swimQuickWidth_(3, 7) : swimQuickWidth_(10, W);
        hh = Math.max(hh, swimTextHeight_(p[1], w - 10, 11, false), swimTextHeight_(p[0], swimQuickWidth_(1, 2) - 10, 11, true));
      });
      var rr = pg.row(hh + 2);
      pair.forEach(function (p, j) {
        var a = j === 0 ? 1 : 8, mid = j === 0 ? 2 : 9, end = j === 0 ? 7 : W;
        if (!p) { pg.fill(rr, a, end, C.soft); return; }
        pg.cell(rr, a, mid, p[0], { bold: true, size: 11, color: C.ink, bg: C.soft, wrap: true, fmt: '@', valign: 'top' });
        pg.cell(rr, mid + 1, end, p[1], { size: 11, color: C.text, bg: C.soft, wrap: true, fmt: '@', valign: 'top' });
      });
    }
    pg.gap(8, C.soft);
  }
  pg.end(swimTF_('Swim Analysis {0} · Kinovea', SWIM_VERSION), swimT_('Ακολουθεί η πλήρης ανάλυση με όλους τους πίνακες'));
}

/**
 * Οι τρεις σελίδες σε γραμμές με ακριβές ύψος: { grid, heights, cols, images: [], charts: [{ key, data, row, col, … fileId }],
 * borders, total, pages: 3, v2: true }, ή null όταν δεν χωρούν (τότε η σελίδα «Με μια ματιά» της 2.8.0). page: { height, cols }.
 */
function swimBuildV2_(race, analysis, extras, kpi, page, chartImages) {
  var H = page && page.height > 0 ? page.height : 0, W = page && page.cols > 0 ? page.cols : 15;
  if (!(H > 600) || W !== 15 || race.relay || race.kind === 'training') return null;
  var d = swimV2Data_(race, analysis, extras, kpi);
  var levels = [
    { gap: 20, pointSize: 12.5, tableSize: 13, meaningSize: 12.5, per: 'auto', steps: true, turnRows: 8, chartH: 380, chartH2: 300, terms: true },
    { gap: 14, pointSize: 12, tableSize: 12, meaningSize: 12, per: 'auto', steps: true, turnRows: 8, chartH: 340, chartH2: 270, terms: true },
    { gap: 10, pointSize: 11.5, tableSize: 11.5, meaningSize: 11.5, per: 100, steps: true, turnRows: 4, chartH: 300, chartH2: 240, terms: true },
    { gap: 8, pointSize: 11, tableSize: 11, meaningSize: 11, per: 200, steps: false, turnRows: 2, chartH: 260, chartH2: 220, terms: false }
  ];
  for (var i = 0; i < levels.length; i++) {
    var lv = levels[i];
    var per = lv.per === 'auto' ? (d.per.rows.length <= 8 ? d.per.step : (d.per.step === 50 ? 100 : 200)) : lv.per;
    var lv1 = {};
    for (var k in lv) if (Object.prototype.hasOwnProperty.call(lv, k)) lv1[k] = lv[k];
    lv1.per = per;
    var pg = new SwimV2Pages_(W, H);
    swimV2Page1_(pg, d, lv1);
    swimV2Page2_(pg, d, lv1);
    swimV2Page3_(pg, d, lv1, chartImages);
    if (pg.over > 0 || pg.pages !== 3) continue;
    var total = pg.heights.reduce(function (a, h) { return a + h; }, 0);
    return { grid: pg.g, heights: pg.heights, cols: W, images: pg.images, charts: pg.charts, borders: pg.borders, total: total,
      level: i, pages: 3, v2: true, data: d };
  }
  return null;
}

// ---- Πλήρης ανάλυση (2.11.0): «Σχόλια» στο τέλος: τι έγινε καλά, τι να προσέξουμε, επεξήγηση

/**
 * Τα σχόλια του αγώνα: { good: [κείμενα], watch: [κείμενα], explain: [[τίτλος, κείμενο]] }. Τι έγινε καλά: οι φάσεις με κέρδος από
 * το ρεκόρ (αλλιώς από την αναφορά), το νέο ρεκόρ, η αναφορά· τι να προσέξουμε: οι φάσεις με απώλεια, η πτώση της ταχύτητας και της
 * συχνότητας· επεξήγηση: τι σημαίνει η εκκίνηση, οι στροφές και ο τερματισμός του αγώνα.
 */
function swimNotesData_(race, analysis, d, pbA) {
  var U = d.U, T = swimFormatTime_, good = [], watch = [];
  var base = d.has.pb ? 'dPb' : (d.has.ref ? 'dRef' : null);
  if (d.pb && d.pb.delta !== null && !d.dq) {
    if (d.pb.delta < -0.005) good.push(swimTF_('Νέο ατομικό ρεκόρ: {0} πιο γρήγορα από τον προηγούμενο καλύτερο χρόνο ({1}{2}).', swimV2F_(-d.pb.delta, 2), T(d.pb.time),
      d.pb.date ? ', ' + d.pb.date : ''));
    else if (d.pb.delta > 0.005) watch.push(swimTF_('{0} από το ατομικό ρεκόρ ({1}{2}).', swimV2Signed_(d.pb.delta), T(d.pb.time), d.pb.date ? ', ' + d.pb.date : ''));
  }
  if (d.ref && d.ref.delta !== null && !d.dq) {
    if (d.ref.delta < -0.005) good.push(swimTF_('Πιο γρήγορα από την αναφορά «{0}» κατά {1}.', d.ref.name, swimV2F_(-d.ref.delta, 2)));
    else if (d.ref.delta > 0.005) watch.push(swimTF_('{0} από την αναφορά «{1}» ({2}).', swimV2Signed_(d.ref.delta), d.ref.name, d.ref.time !== null ? T(d.ref.time) : ''));
  }
  if (base) {
    var phases = d.phases.filter(function (p) { return p[base] !== null && p[base] !== undefined; });
    var gains = phases.filter(function (p) { return p[base] < -0.005; }).sort(function (a, b) { return a[base] - b[base]; }).slice(0, 4);
    var losses = phases.filter(function (p) { return p[base] > 0.005; }).sort(function (a, b) { return b[base] - a[base]; }).slice(0, 4);
    var line = function (p) {
      var det = base === 'dPb' ? swimV2Details_(p, d, analysis, pbA) : [];
      return swimV2Sentence_(swimV2PhaseSubject_(p, U, d) + ': ' + swimV2Versus_(p[base], base === 'dPb')) + (det.length ? ' ' + swimV2Sentence_(det.join(', ')) : '');
    };
    gains.forEach(function (p) { good.push(line(p)); });
    losses.forEach(function (p) { watch.push(line(p)); });
  }
  // Ο ρυθμός και οι χεριές μέσα στον αγώνα.
  var vels = [];
  d.clean.cats.forEach(function (c, i) { if (d.clean.speed.race[i] !== null) vels.push({ c: c, v: d.clean.speed.race[i], s: d.clean.styles[i] }); });
  // 2.15.0: στη μικτή μόνο τα τμήματα του στυλ του τέλους (η ταχύτητα δεν συγκρίνεται από στυλ σε στυλ).
  if (d.im && vels.length) {
    var lastStyle = vels[vels.length - 1].s;
    vels = vels.filter(function (x) { return x.s === lastStyle; });
  }
  if (vels.length >= 2) {
    var hi = vels.reduce(function (a, b) { return b.v > a.v ? b : a; }), last = vels[vels.length - 1];
    var lo = vels.reduce(function (a, b) { return b.v < a.v ? b : a; });
    var drop = hi.v > 0 ? (hi.v - last.v) / hi.v : 0;
    // 2.15.0: «σταθερή» όταν όλα τα τμήματα είναι μέσα στο 3% (όχι μόνο το πιο γρήγορο με το τελευταίο: μια πτώση στη μέση δεν φαινόταν).
    var spread = hi.v > 0 ? (hi.v - lo.v) / hi.v : 0;
    if (drop >= 0.05 && last !== hi) watch.push(swimTF_('Η ταχύτητα της καθαρής κολύμβησης έπεσε {0}% από τα {1}{2} ({3} μ./δλ.) στα {4}{2} ({5} μ./δλ.).',
      Math.round(drop * 100), hi.c, U, swimV2F_(hi.v, 2), last.c, swimV2F_(last.v, 2)));
    else if (spread < 0.03 && !d.im) good.push(swimT_('Σταθερή ταχύτητα κολύμβησης ως το τέλος (πτώση κάτω από 3%).'));
  }
  if (d.halves && !d.im) {
    var first = swimV2Stroke_(analysis, 0, d.halves.at), second = swimV2Stroke_(analysis, d.halves.at, d.distance);
    if (first.sr !== null && second.sr !== null && first.sr - second.sr >= 2)
      watch.push(swimTF_('Η συχνότητα των χεριών έπεσε από {0} σε {1} κύκλους/λεπτό στο 2ο {2}.', swimV2F_(first.sr, 1), swimV2F_(second.sr, 1), d.halves.at));
    if (first.dps !== null && second.dps !== null && second.dps - first.dps >= -0.02 && first.sr !== null && second.sr !== null && Math.abs(first.sr - second.sr) < 2)
      good.push(swimTF_('Σταθερές χεριές: συχνότητα {0} → {1} κύκλοι/λεπτό, μήκος χεριάς {2} → {3} μ.', swimV2F_(first.sr, 1), swimV2F_(second.sr, 1),
        swimV2F_(first.dps, 2), swimV2F_(second.dps, 2)));
  }
  var explain = [];
  var sm = swimV2StartMeaning_(d), fm = swimV2FinishMeaning_(d);
  var turns = d.turns.filter(function (t) { return t.tWall !== null || t.inOut !== null; });
  if (sm.text) explain.push([swimT_('Εκκίνηση'), sm.text]);
  if (turns.length) explain.push([turns.length > 1 ? swimT_('Στροφές') : swimTF_('Στροφή στα {0}{1}', turns[0].wall, U), swimV2TurnMeaning_(d, turns).text]);
  if (fm.text) explain.push([swimT_('Τερματισμός'), fm.text]);
  var speed = swimV2SpeedText_(d), stroke = swimV2StrokeText_(d);
  if (speed || stroke) explain.push([swimT_('Κολύμβηση'), [speed, stroke].filter(function (v) { return v; }).join(' ')]);
  return { good: good.slice(0, 6), watch: watch.slice(0, 6), explain: explain.filter(function (x) { return x[1]; }), terms: swimV2Terms_(d) };
}

/**
 * Τα σχόλια ως γραμμές για το τέλος της πλήρους ανάλυσης: { grid, heights, cols, borders, images: [], charts: [], total }, ή null.
 * page: { height, cols, used (px της τελευταίας σελίδας της αναφοράς) }. Αν δεν χωρούν στο υπόλοιπο της σελίδας, μια κενή γραμμή στην
 * αρχή τα φέρνει στην επόμενη.
 */
function swimBuildNotes_(race, analysis, extras, kpi, page) {
  var H = page && page.height > 0 ? page.height : 0, W = page && page.cols > 0 ? page.cols : 15;
  if (!(H > 600) || W !== 15 || race.relay || race.kind === 'training') return null;
  var d = swimV2Data_(race, analysis, extras, kpi);
  var x = extras || {};
  var n = swimNotesData_(race, analysis, d, x.pb ? x.pb.analysis : null);
  if (!n.good.length && !n.watch.length && !n.explain.length) return null;
  var C = SWIM_V2_COLORS;
  var pg = new SwimV2Pages_(W, H);
  var lead = pg.row(2);
  var t = pg.row(swimV2LineH_(20, 1) + 6);
  pg.cell(t, 1, W, swimT_('Σχόλια'), { bold: true, size: 20, color: C.ink, fmt: '@', valign: 'bottom' });
  var s = pg.row(swimV2LineH_(11, 1));
  pg.cell(s, 1, W, swimT_('Τι έγινε καλά, τι να προσέξουμε και τι σημαίνουν οι τιμές του αγώνα'), { size: 11, color: C.dim, fmt: '@' });
  pg.gap(5, C.accent);
  pg.gap(14);
  var list = function (title, items, tone) {
    if (!items.length) return;
    var tc = swimV2ToneColors_(tone);
    var h = pg.row(swimV2LineH_(15, 1) + 4);
    pg.cell(h, 1, W, title, { bold: true, size: 15, color: tc.fg, fmt: '@', valign: 'bottom' });
    items.forEach(function (text) {
      var line = '•  ' + text;
      var r = pg.row(swimTextHeight_(line, swimQuickWidth_(1, W) - 10, 12.5, false) + 4);
      pg.cell(r, 1, W, line, { size: 12.5, color: C.ink, bg: tc.bg, wrap: true, fmt: '@', valign: 'top' });
      pg.border(r, 1, r, W, C.white, 'thick', 'bottom');
    });
    pg.gap(14);
  };
  list(swimT_('Τι έγινε καλά'), n.good, 'gain');
  list(swimT_('Τι να προσέξουμε'), n.watch, 'loss');
  if (n.explain.length || n.terms.length) {
    var e = pg.row(swimV2LineH_(15, 1) + 4);
    pg.cell(e, 1, W, swimT_('Επεξήγηση'), { bold: true, size: 15, color: C.accent, fmt: '@', valign: 'bottom' });
    n.explain.forEach(function (x2) {
      var hh = Math.max(swimTextHeight_(x2[1], swimQuickWidth_(3, W) - 10, 12, false), swimTextHeight_(x2[0], swimQuickWidth_(1, 2) - 10, 12, true));
      var r = pg.row(hh + 4);
      pg.cell(r, 1, 2, x2[0], { bold: true, size: 12, color: C.ink, bg: C.soft, wrap: true, fmt: '@', valign: 'top' });
      pg.cell(r, 3, W, x2[1], { size: 12, color: C.ink, bg: C.soft, wrap: true, fmt: '@', valign: 'top' });
      pg.border(r, 1, r, W, C.white, 'thick', 'bottom');
    });
    pg.gap(10);
    n.terms.forEach(function (x3) {
      var hh = Math.max(swimTextHeight_(x3[1], swimQuickWidth_(3, W) - 10, 11, false), swimTextHeight_(x3[0], swimQuickWidth_(1, 2) - 10, 11, true));
      var r = pg.row(hh + 2);
      pg.cell(r, 1, 2, x3[0], { bold: true, size: 11, color: C.ink, wrap: true, fmt: '@', valign: 'top' });
      pg.cell(r, 3, W, x3[1], { size: 11, color: C.text, wrap: true, fmt: '@', valign: 'top' });
      pg.border(r, 1, r, W, C.light, 'solid', 'bottom');
    });
  }
  pg.gap(10);
  var total = pg.heights.reduce(function (a, h) { return a + h; }, 0);
  // Σε νέα σελίδα όταν δεν χωρά στο υπόλοιπο της τελευταίας σελίδας της αναφοράς (και χωρά σε μία σελίδα).
  var used = page.used > 0 ? page.used : 0, rest = H - used;
  if (used > 0 && total > rest && rest > 6) pg.heights[lead - 1] = rest - 2;
  total = pg.heights.reduce(function (a, h) { return a + h; }, 0);
  return { grid: pg.g, heights: pg.heights, cols: W, images: [], charts: [], borders: pg.borders, total: total, notes: true };
}

// ---- PDF (2.11.0): σύντομη και πλήρης ανάλυση στο αντίγραφο του φύλλου

/**
 * Τι θα έχει το PDF: { short: η σύντομη ανάλυση (οι τρεις σελίδες), full: η πλήρης (η αναφορά), separate (2.12.0): και τα δύο σε δύο
 * χωριστά αρχεία }. Από το Kinovea (pdfParts, 2.11.0)· αλλιώς (παλιότερο Kinovea, μενού του Sheet) το Script Property SWIM_PDF_PARTS
 * (short / full / both / separate), αλλιώς η πλήρης όπως πριν.
 */
function swimPdfParts_(req) {
  var p = req && req.pdfParts;
  if (p && typeof p === 'object' && (p.short === true || p.full === true)) {
    var parts = { short: p.short === true, full: p.full === true };
    if (p.separate === true && parts.short && parts.full) parts.separate = true;
    return parts;
  }
  var stored = '';
  try { stored = String(swimProps_().getProperty('SWIM_PDF_PARTS') || '').toLowerCase(); } catch (e) { stored = ''; }
  if (stored === 'short') return { short: true, full: false };
  if (stored === 'both') return { short: true, full: true };
  if (stored === 'separate') return { short: true, full: true, separate: true };
  return { short: false, full: true };
}

/** Πόσα px της τελευταίας σελίδας πιάνει η αναφορά (για τα σχόλια στο τέλος της). */
function swimLastPageUsed_(layout) {
  if (!layout || !layout.grid || !layout.print || !(layout.page && layout.page.height > 0)) return 0;
  try { return swimPageTop_(layout.grid, layout.print.rows + 1, layout.page.height); } catch (e) { return 0; }
}

/**
 * Οι σελίδες της αρχής και του τέλους του PDF για τα μέρη που ζητήθηκαν: { parts, v1 (η «Με μια ματιά» της 2.8.0), v2 (η σύντομη),
 * notes (τα σχόλια στο τέλος της πλήρους) }. Η σύντομη που δεν χωρά σε τρεις σελίδες: η πλήρης όπως πριν.
 */
function swimPdfPages_(race, analysis, extras, kpi, layout, parts) {
  var out = { parts: parts, v1: null, v2: null, notes: null };
  if (race.kind === 'training' || !layout.page || !(layout.page.height > 0)) return out;
  var page = { height: layout.page.height, cols: layout.print.cols };
  if (parts.short) {
    try { out.v2 = swimBuildV2_(race, analysis, extras, kpi, page, race.chartImages || {}); } catch (e) { out.v2 = null; }
  }
  var full = parts.full || !out.v2;
  if (full && !out.v2) {
    try { out.v1 = swimBuildQuickLook_(race, analysis, extras, kpi, page); } catch (e) { out.v1 = null; }
  }
  if (full && !(parts.short && out.v2)) {
    try {
      out.notes = swimBuildNotes_(race, analysis, extras, kpi, { height: page.height, cols: page.cols, used: swimLastPageUsed_(layout) });
    } catch (e) { out.notes = null; }
  }
  return out;
}

/** Οι γραμμές ενός σχεδίου (πρώτη σελίδα, σύντομη, σχόλια) σε ένα φύλλο από τη γραμμή at: τιμές, μορφή, ενώσεις, πλαίσια, ύψη, εικόνες. */
function swimRenderBlock_(sheet, q, at) {
  var g = q.grid, n = q.heights.length, W = q.cols, base = (at || 1) - 1;
  var values = [], bgs = [], weights = [], colors = [], sizes = [], aligns = [], wraps = [], valigns = [], byFormat = {};
  for (var r = 1; r <= n; r++) {
    var vr = [], br = [], wr = [], cr = [], zr = [], ar = [], wp = [], vl = [];
    for (var c = 1; c <= W; c++) {
      var cell = g.get(r, c) || {};
      vr.push(cell.v === undefined || cell.v === null ? '' : cell.v);
      if (cell.fmt) (byFormat[cell.fmt] = byFormat[cell.fmt] || []).push(swimA1_(r + base, c));
      br.push(cell.bg || '#ffffff');
      wr.push(cell.bold ? 'bold' : 'normal');
      cr.push(cell.color || SWIM_COLORS.text);
      zr.push(swimFontSize_(cell.size));
      ar.push(cell.align || 'left');
      wp.push(!!cell.wrap);
      vl.push(cell.valign || 'middle');
    }
    values.push(vr); bgs.push(br); weights.push(wr); colors.push(cr); sizes.push(zr); aligns.push(ar); wraps.push(wp); valigns.push(vl);
  }
  var range = sheet.getRange(at || 1, 1, n, W);
  range.breakApart();
  range.setBorder(false, false, false, false, false, false);
  Object.keys(byFormat).forEach(function (fmt) { sheet.getRangeList(byFormat[fmt]).setNumberFormat(fmt); });
  range.setFontFamily(SWIM_FONT);
  range.setValues(values);
  range.setBackgrounds(bgs);
  range.setFontWeights(weights);
  range.setFontStyles(values.map(function (vr) { return vr.map(function () { return 'normal'; }); }));
  range.setFontColors(colors);
  range.setFontSizes(sizes);
  range.setHorizontalAlignments(aligns);
  range.setWraps(wraps);
  range.setVerticalAlignments(valigns);
  g.merges.forEach(function (m) { sheet.getRange(m[0] + base, m[1], m[2] - m[0] + 1, m[3] - m[1] + 1).merge(); });
  g.boxes.forEach(function (b) {
    sheet.getRange(b[0] + base, b[1], b[2] - b[0] + 1, b[3] - b[1] + 1).setBorder(true, true, true, true, true, true, SWIM_COLORS.border, SpreadsheetApp.BorderStyle.SOLID);
  });
  (q.borders || []).forEach(function (b) {
    try {
      var rg = sheet.getRange(b.r1 + base, b.c1, b.r2 - b.r1 + 1, b.c2 - b.c1 + 1);
      var style = b.style === 'thick' ? SpreadsheetApp.BorderStyle.SOLID_THICK : SpreadsheetApp.BorderStyle.SOLID;
      if (b.sides === 'top') rg.setBorder(true, null, null, null, null, null, b.color, style);
      else if (b.sides === 'bottom') rg.setBorder(null, null, true, null, null, null, b.color, style);
      else if (b.sides === 'left') rg.setBorder(null, true, null, null, null, null, b.color, style);
      else rg.setBorder(true, true, true, true, null, null, b.color, style);
    } catch (e) { /* χωρίς αυτή τη γραμμή */ }
  });
  var from = 1;
  for (var i = 2; i <= n + 1; i++) {
    if (i <= n && q.heights[i - 1] === q.heights[from - 1]) continue;
    swimForceRowHeights_(sheet, from + base, i - from, q.heights[from - 1]);
    from = i;
  }
  (q.images || []).forEach(function (img) {
    try {
      var blob = DriveApp.getFileById(img.fileId).getBlob();
      var im = sheet.insertImage(blob, img.col, img.row + base, img.offsetX, img.offsetY);
      var w = img.width, h = img.height;
      var w0 = swimImageSize_(im, 'Width'), h0 = swimImageSize_(im, 'Height');
      if (img.fit && w0 > 0 && h0 > 0) {
        var s = Math.min(img.width / w0, img.height / h0);
        w = Math.max(1, Math.round(w0 * s));
        h = Math.max(1, Math.round(h0 * s));
        var atc = swimColumnAt_(img.x + Math.round((img.width - w) / 2));
        im.setAnchorCell(sheet.getRange(img.row + base, atc.col)).setAnchorCellXOffset(atc.offset);
      }
      im.setWidth(w).setHeight(h);
    } catch (e) { /* η σελίδα χωρίς την εικόνα */ }
  });
  (q.charts || []).forEach(function (ch, k) {
    // Η εικόνα του Kinovea για τις τρέχουσες τιμές, αλλιώς γράφημα του Google με τις τιμές έξω από την περιοχή του PDF.
    if (ch.fileId && swimInsertChartImage_(sheet, { row: ch.row + base, col: ch.col, offsetX: ch.offsetX, offsetY: ch.offsetY,
      width: ch.width, height: ch.height, key: ch.key }, ch.fileId)) return;
    try { swimInsertV2Chart_(sheet, ch, base, W + 2 + k * 6); } catch (e2) { /* χωρίς το γράφημα */ }
  });
}

/** Γράφημα του Google για ένα γράφημα της σύντομης ανάλυσης (όταν δεν υπάρχει εικόνα του Kinovea): οι τιμές από τη στήλη col0. */
function swimInsertV2Chart_(sheet, ch, base, col0) {
  var data = ch.data, n = data.categories.length;
  if (!n) return;
  var r0 = ch.row + base;
  var need = col0 + data.series.length;
  if (sheet.getMaxColumns() < need) sheet.insertColumnsAfter(sheet.getMaxColumns(), need - sheet.getMaxColumns());
  if (sheet.getMaxRows() < r0 + n) sheet.insertRowsAfter(sheet.getMaxRows(), r0 + n - sheet.getMaxRows());
  var values = [[''].concat(data.series.map(function (s) { return s.name; }))];
  for (var i = 0; i < n; i++) values.push([data.categories[i]].concat(data.series.map(function (s) {
    var v = s.values[i]; return v === null || v === undefined ? '' : Math.round(v * 1000) / 1000;
  })));
  sheet.getRange(r0, col0, n + 1, values[0].length).setValues(values);
  var series = {};
  data.series.forEach(function (s, j) {
    series[j] = { color: s.color, lineWidth: s.width || 2, pointSize: j === 0 ? 7 : 4 };
    if (s.dash === 'dash') series[j].lineDashStyle = [8, 5];
    if (s.dash === 'dot') series[j].lineDashStyle = [2, 3];
  });
  var text = { fontName: SWIM_FONT, fontSize: 12, color: SWIM_V2_COLORS.dim };
  var options = {
    title: '', width: ch.width, height: ch.height, fontName: SWIM_FONT, backgroundColor: '#FFFFFF', series: series,
    legend: { position: data.series.length > 1 ? 'top' : 'none', textStyle: text }, interpolateNulls: true, curveType: 'none',
    chartArea: { left: 64, top: 36, width: Math.max(120, ch.width - 88), height: Math.max(80, ch.height - 84) },
    vAxis: { textStyle: text, gridlines: { color: SWIM_V2_COLORS.light } }, hAxis: { textStyle: text }
  };
  swimInsertChart_(sheet, { type: 'line', ranges: [swimA1_(r0 + 1, col0) + ':' + swimA1_(r0 + n, col0),
    swimA1_(r0, col0 + 1) + ':' + swimA1_(r0 + n, col0 + data.series.length)], row: r0, col: ch.col, offsetX: ch.offsetX, offsetY: ch.offsetY,
    width: ch.width, height: ch.height }, options);
}

/**
 * Αντίγραφο του φύλλου του αγώνα για το PDF: οι σελίδες top στην αρχή (γραμμές με ύψος ακριβώς σελίδες· οι εικόνες και τα
 * γραφήματα της αναφοράς κατεβαίνουν μαζί με τις γραμμές τους) και τα σχόλια tail μετά την αναφορά (area.rows γραμμές).
 * Επιστρέφει { sheet, top (γραμμές στην αρχή), tail (γραμμές στο τέλος) }.
 */
function swimPdfCopySheet_(ss, sheet, top, tail, area) {
  var now = Date.now();
  ss.getSheets().forEach(function (s) {
    // Μόνο τα αντίγραφα που ξέμειναν (όνομα: το πρόθεμα και η ώρα τους), όχι άλλα φύλλα με όμοιο όνομα.
    var name = s.getName(), stamp = name.substring(SWIM_QUICK_PREFIX.length);
    if (name.indexOf(SWIM_QUICK_PREFIX) === 0 && /^\d+$/.test(stamp) && now - Number(stamp) > 10 * 60 * 1000) {
      try { ss.deleteSheet(s); } catch (e) { /* σε χρήση */ }
    }
  });
  var count = function (sh) {
    var c = { images: 0, charts: 0 };
    try { c.images = sh.getImages().length; } catch (e) { /* παλιότερο Apps Script */ }
    try { c.charts = sh.getCharts().length; } catch (e2) { /* τίποτα */ }
    return c;
  };
  var source = count(sheet);
  var copy = sheet.copyTo(ss);
  try {
    copy.setName(SWIM_QUICK_PREFIX + now);
    // Το αντίγραφο πρέπει να έχει όλες τις εικόνες και τα γραφήματα της αναφοράς· αλλιώς το PDF γίνεται όπως πριν.
    var copied = count(copy);
    if (copied.images !== source.images || copied.charts !== source.charts) throw new Error('copy without the images of the report');
    var n = top ? top.heights.length : 0;
    if (n > 0) {
      var images = [], charts = [];
      try { images = copy.getImages().map(function (im) { var a = im.getAnchorCell(); return { row: a.getRow(), col: a.getColumn() }; }); } catch (e) { images = []; }
      try { charts = copy.getCharts().map(function (ch) { var i = ch.getContainerInfo(); return { row: i.getAnchorRow(), col: i.getAnchorColumn(), x: i.getOffsetX(), y: i.getOffsetY() }; }); } catch (e2) { charts = []; }
      copy.insertRowsBefore(1, n);
      // Όσα δεν κατέβηκαν μόνα τους με τις γραμμές τους κατεβαίνουν εδώ (ξανά από το φύλλο, με την ίδια σειρά).
      try {
        var nowImages = copy.getImages();
        if (nowImages.length === images.length) nowImages.forEach(function (im, i) {
          var a = im.getAnchorCell();
          if (a.getRow() === images[i].row && a.getColumn() === images[i].col) im.setAnchorCell(copy.getRange(images[i].row + n, images[i].col));
        });
      } catch (e3) { /* όπως είναι */ }
      try {
        var nowCharts = copy.getCharts();
        if (nowCharts.length === charts.length) nowCharts.forEach(function (ch, i) {
          var info = ch.getContainerInfo(), x = charts[i];
          if (info.getAnchorRow() === x.row && info.getAnchorColumn() === x.col)
            copy.updateChart(ch.modify().setPosition(x.row + n, x.col, x.x, x.y).build());
        });
      } catch (e4) { /* όπως είναι */ }
      // Όλα στη θέση τους, μία σελίδα πιο κάτω· αλλιώς το PDF όπως πριν.
      var moved = copy.getImages().map(function (im) { return im.getAnchorCell().getRow(); }).sort(function (a, b) { return a - b; });
      var want = images.map(function (x) { return x.row + n; }).sort(function (a, b) { return a - b; });
      if (JSON.stringify(moved) !== JSON.stringify(want)) throw new Error('the images of the report did not move');
      var movedCharts = copy.getCharts().map(function (ch) { return ch.getContainerInfo().getAnchorRow(); }).sort(function (a, b) { return a - b; });
      var wantCharts = charts.map(function (x) { return x.row + n; }).sort(function (a, b) { return a - b; });
      if (JSON.stringify(movedCharts) !== JSON.stringify(wantCharts)) throw new Error('the charts of the report did not move');
      swimRenderBlock_(copy, top, 1);
    }
    var m = tail ? tail.heights.length : 0;
    if (m > 0 && area && area.rows > 0) {
      // Τα σχόλια σε νέες γραμμές μετά την αναφορά (ό,τι υπάρχει πιο κάτω στο φύλλο κατεβαίνει, δεν σβήνεται).
      var after = n + area.rows;
      copy.insertRowsAfter(after, m);
      swimRenderBlock_(copy, tail, after + 1);
    }
    SpreadsheetApp.flush();
    return { sheet: copy, rows: n, top: n, tail: m };
  } catch (e) {
    try { ss.deleteSheet(copy); } catch (e2) { /* σβήνεται την επόμενη φορά */ }
    throw e;
  }
}

/**
 * Μενού: πώς σχεδιάζει το Google τα γραφήματα στο PDF. Σε προσωρινό φύλλο, το ίδιο γράφημα με τις ρυθμίσεις των
 * reports, με απλούστερες και με τις ρυθμίσεις της έκδοσης 2.2.0· από το μέγεθος του PDF φαίνεται ποιο σχεδιάστηκε
 * ολόκληρο (ένα γράφημα μόνο με τον τίτλο του προσθέτει ελάχιστα).
 */
function swimChartsCheck() {
  var html = '<div style="font-family:Arial;font-size:13px;line-height:1.5">' + swimChartsCheckHtml_(swimReportsSpreadsheet_()) + '</div>';
  SpreadsheetApp.getUi().showModalDialog(HtmlService.createHtmlOutput(html).setWidth(520).setHeight(320), 'Γραφήματα στο PDF');
}

function swimChartsCheckHtml_(ss) {
  var sh = ss.insertSheet('_swim_chart_check_' + Date.now());
  var results = [];
  try {
    var data = [['Απόσταση', 'Αγώνας', 'PB'], [15, 2.33, 2.34], [25, 1.79, 1.76], [35, 1.74, 1.76], [45, 1.73, 1.72], [50, 1.72, 1.73]];
    sh.getRange(1, 1, data.length, 3).setValues(data);
    var spec = { type: 'line', title: 'Ταχύτητα ανά τμήμα (m/s)', ranges: ['A2:A6', 'B2:C6'], row: 8, col: 1, width: SWIM_PAIR.width,
      height: SWIM_CHART_H, colors: [SWIM_COLORS.athlete, SWIM_COLORS.pb], vTitle: 'm/s', hTitle: 'μ.', labels: ['Αγώνας', 'PB'] };
    var variants = [
      { name: 'απλό γράφημα (μέτρο σύγκρισης)', options: function () { return { title: spec.title, width: spec.width, height: spec.height }; } },
      { name: 'ρυθμίσεις των reports', options: function () { return swimChartOptions_(spec); } },
      { name: 'χωρίς άξονες και περιοχή', options: function () { var o = swimChartOptions_(spec); delete o.vAxes; delete o.hAxis; delete o.chartArea; return o; } },
      { name: 'περιοχή σε % (έκδοση 2.2.0)', options: function () { var o = swimChartOptions_(spec); o.chartArea = { left: 70, top: 48, width: '74%', height: '58%' }; return o; } }
    ];
    // 2.9.5: και με τις τιμές πάνω στη σειρά του αθλητή, όπως τα γραφήματα του Google στα report 2.5–2.9.4.
    if (SWIM_PDF_CHARTS) {
      variants.push({ name: 'τιμές πάνω στη σειρά (έκδοση 2.5–2.9.4)', options: function () {
        var labeled = JSON.parse(JSON.stringify(spec));
        labeled.dataLabels = true;
        return swimChartOptions_(labeled);
      } });
    }
    var area = { rows: spec.row + SWIM_CHART_ROWS, cols: 8 };
    SpreadsheetApp.flush();
    var empty = swimPdfFetch_(swimPdfUrl_(ss, sh, area)).getBytes().length;
    variants.forEach(function (v) {
      sh.getCharts().forEach(function (c) { sh.removeChart(c); });
      swimInsertChart_(sh, spec, v.options());
      SpreadsheetApp.flush();
      Utilities.sleep(3000);
      var res = { name: v.name, bytes: swimPdfFetch_(swimPdfUrl_(ss, sh, area)).getBytes().length - empty };
      // 2.9.5: και η εικόνα του γραφήματος (getAs), όπως μπαίνει στο PDF όταν δεν υπάρχει εικόνα του Kinovea.
      if (SWIM_PDF_CHARTS) {
        try { res.image = sh.getCharts()[0].getAs('image/png').getBytes().length; } catch (e3) { res.image = null; }
      }
      results.push(res);
    });
  } catch (e) {
    return '<p style="color:#c06e00">⚠ Ο έλεγχος δεν ολοκληρώθηκε: ' + String(e && e.message ? e.message : e) + '</p>';
  } finally {
    ss.deleteSheet(sh);
  }
  var ref = results[0].bytes;
  if (!(ref > 1500)) return '<p style="color:#c06e00">⚠ Ούτε το απλό γράφημα σχεδιάστηκε στο PDF (' + ref + ' bytes): το πρόβλημα δεν είναι οι ρυθμίσεις.</p>';
  var drawn = function (r) { return r.bytes >= 0.5 * ref; };
  // 2.9.5: η εικόνα του γραφήματος (getAs) με το μέγεθός της, απέναντι στην εικόνα του απλού γραφήματος.
  var refImage = results[0].image;
  var imageCell = function (r) {
    if (r.image === undefined) return '';
    if (r.image === null || !(refImage > 0)) return '<td>εικόνα: –</td>';
    return '<td style="text-align:right">εικόνα: ' + r.image + ' bytes ' + (r.image >= 0.5 * refImage ? '✔' : '✖') + '</td>';
  };
  var rows = results.map(function (r) {
    return '<tr><td>' + r.name + '</td><td style="text-align:right">' + r.bytes + ' bytes</td><td>' + (drawn(r) ? '✔ ολόκληρο' : '✖ μόνο ο τίτλος') + '</td>' +
      imageCell(r) + '</tr>';
  }).join('');
  var verdict = drawn(results[1])
    ? '<p style="color:#2e8b57">✔ Τα γραφήματα των reports σχεδιάζονται ολόκληρα στο PDF.</p>'
    : '<p style="color:#c06e00">⚠ Με τις ρυθμίσεις των reports το γράφημα δεν σχεδιάστηκε. Στείλε αυτόν τον πίνακα για διόρθωση.</p>';
  return verdict + '<table style="border-collapse:collapse" cellpadding="4">' + rows + '</table>';
}

/** Μενού: ξαναμετρά το ύψος της σελίδας του PDF και δείχνει το αποτέλεσμα. */
function swimPdfPagesCheck() {
  var ss = swimReportsSpreadsheet_();
  var props = swimProps_();
  var width = swimLayoutWidth_(15);
  [15, 17].forEach(function (nc) { props.deleteProperty('SWIM_PDF_PAGE_' + swimLayoutWidth_(nc)); });
  var h = swimPdfPageHeight_(ss, width);
  var stored = swimPdfStored_(width);
  var measured = !!(stored && stored.h > 0);
  var html = '<div style="font-family:Arial;font-size:13px;line-height:1.5">' +
    (measured
      ? '<p style="color:#2e8b57">✔ Μετρήθηκε: μία σελίδα A4 του PDF χωράει <b>' + h + ' px</b> του φύλλου (πλάτος ' + width + ' px).</p>'
      : '<p style="color:#c06e00">⚠ Η μέτρηση δεν έγινε' + (stored && stored.error ? ' (' + stored.error + ')' : '') +
        '. Χρησιμοποιείται ο υπολογισμός από τις διαστάσεις του A4: ' + h + ' px.</p>') +
    '<p>Τα reports στήνονται ξανά με αυτές τις αλλαγές σελίδας στην επόμενη ενημέρωσή τους από το Kinovea ' +
    'ή με «PDF της επιλεγμένης ανάλυσης».</p></div>';
  SpreadsheetApp.getUi().showModalDialog(HtmlService.createHtmlOutput(html).setWidth(480).setHeight(210), 'Σελίδες PDF');
}

// ---------------------------------------------------------------------------------------------
// Εικόνες: στιγμιότυπα της τεχνικής ανάλυσης και βιβλιοθήκη elite καρέ (στο Drive, φάκελος "Swim Race Reports")
// ---------------------------------------------------------------------------------------------

var SWIM_SNAPSHOT_FOLDER = 'Στιγμιότυπα';
var SWIM_ELITE_FOLDER = 'Elite καρέ';
/**
 * (2.9.7) Η κοινή μάθηση των Kinovea: μία γραμμή ανά απάντηση (αύξων, id, ποιο Kinovea, πότε, είδος, η απάντηση σε JSON: μόνο
 * αριθμοί και κωδικοί, χωρίς ονόματα), με τη σειρά που ήρθαν. Μη σβήνεις γραμμές: τα Kinovea ζητούν τις νέες από τον αύξοντα.
 */
var SWIM_LEARNING_SHEET = 'Μάθηση Kinovea';
var SWIM_LEARNING_HEADERS = ['Αύξων', 'Id', 'Kinovea', 'Ημερομηνία', 'Είδος', 'Απάντηση'];

/**
 * (2.16.5) Η κοινή μάθηση της τεχνικής ανάλυσης: ίδιες στήλες, μία γραμμή ανά βαθμολογία του προπονητή σε κριτήριο που μέτρησε το
 * πρόγραμμα (είδος techeval: ο κωδικός της ανάλυσης, της φάσης, της λίστας και του κριτηρίου, η μέτρηση, καλό ή λάθος) ή ανά
 * βαθμολογία που σβήστηκε (είδος techeval~forget). Μόνο αριθμοί και κωδικοί, χωρίς ονόματα. Μη σβήνεις γραμμές.
 */
var SWIM_TECH_LEARNING_SHEET = 'Μάθηση τεχνικής';

/** Απαντήσεις ανά αίτημα το πολύ (την πρώτη φορά ένα Kinovea παίρνει μόνο τις πιο πρόσφατες τόσες). */
var SWIM_LEARNING_MAX_PULL = 6000;

/** Το φύλλο της μάθησης (name: της τεχνικής, 2.16.5· αλλιώς η μάθηση των σημαδιών). */
function swimLearningSheet_(create, name) {
  name = name || SWIM_LEARNING_SHEET;
  var ss = swimReportsSpreadsheet_();
  var sh = ss.getSheetByName(name);
  if (!sh && create) {
    sh = ss.insertSheet(name);
    sh.getRange(1, 1, 1, SWIM_LEARNING_HEADERS.length).setValues([SWIM_LEARNING_HEADERS]).setFontWeight('bold');
    // Κείμενο, όχι ημερομηνίες ή αριθμοί που αλλάζει το Sheets.
    sh.getRange(1, 2, 1, SWIM_LEARNING_HEADERS.length - 1).setNumberFormat('@');
    sh.setFrozenRows(1);
  }
  return sh;
}

/**
 * Οι απαντήσεις ενός Kinovea (req.records, req.origin): μπαίνουν όσες δεν υπάρχουν ήδη (το id τους), στο τέλος του φύλλου (name: το
 * φύλλο της μάθησης της τεχνικής, όπου μπαίνουν μόνο είδη techeval). Επιστρέφει πόσες μπήκαν και τον τελευταίο αύξοντα.
 */
function swimLearningPush_(req, name) {
  var records = Array.isArray(req.records) ? req.records : [];
  var origin = String(req.origin || '').slice(0, 64);
  var tech = name === SWIM_TECH_LEARNING_SHEET;
  var sh = swimLearningSheet_(true, name);
  var last = sh.getLastRow();
  var seen = {};
  if (last > 1) {
    var ids = sh.getRange(2, 2, last - 1, 1).getValues();
    for (var i = 0; i < ids.length; i++) seen[String(ids[i][0])] = true;
  }

  var rows = [];
  var seq = Math.max(0, last - 1);
  records.forEach(function (r) {
    if (!r || typeof r !== 'object' || Array.isArray(r)) return;
    var id = String(r.Id || '').slice(0, 64);
    var kind = String(r.Kind || '').slice(0, 80);
    if (!id || !kind || seen[id]) return;
    // Στη μάθηση της τεχνικής μόνο οι βαθμολογίες της (είδη techeval), όχι απαντήσεις των σημαδιών από λάθος.
    if (tech && kind.indexOf('techeval') !== 0) return;
    if (!r.Origin) r.Origin = origin;
    var json = JSON.stringify(r);
    if (json.length > 40000) return;
    seen[id] = true;
    seq++;
    rows.push([seq, id, String(r.Origin).slice(0, 64), String(r.Date || ''), kind, json]);
  });

  if (rows.length) {
    var range = sh.getRange(last + 1, 1, rows.length, SWIM_LEARNING_HEADERS.length);
    sh.getRange(last + 1, 2, rows.length, SWIM_LEARNING_HEADERS.length - 1).setNumberFormat('@');
    range.setValues(rows);
  }
  return { ok: true, version: SWIM_VERSION, stored: rows.length, seq: seq };
}

/**
 * Οι απαντήσεις μετά τον αύξοντα req.since (το πολύ req.max): την πρώτη φορά (since 0) οι πιο πρόσφατες. «more»: υπάρχουν κι άλλες.
 * name: το φύλλο της μάθησης της τεχνικής (2.16.5).
 */
function swimLearningPull_(req, name) {
  var sh = swimLearningSheet_(false, name);
  var total = sh ? Math.max(0, sh.getLastRow() - 1) : 0;
  var since = Math.max(0, Math.floor(Number(req.since) || 0));
  var max = Math.max(1, Math.min(SWIM_LEARNING_MAX_PULL, Math.floor(Number(req.max) || 2000)));
  // Το φύλλο άδειασε ή αντικαταστάθηκε: όλα ξανά (από τα πιο πρόσφατα).
  if (since > total) since = 0;
  var from = since === 0 ? Math.max(0, total - max) : since;
  var count = Math.max(0, Math.min(max, total - from));
  var records = [];
  if (count > 0) {
    var values = sh.getRange(from + 2, 1, count, SWIM_LEARNING_HEADERS.length).getValues();
    values.forEach(function (v) {
      try {
        var r = JSON.parse(String(v[5]));
        if (r && typeof r === 'object' && !Array.isArray(r)) {
          if (!r.Origin) r.Origin = String(v[2]);
          records.push(r);
        }
      } catch (e) {
        // Γραμμή που άλλαξε με το χέρι: παραλείπεται.
      }
    });
  }
  return { ok: true, version: SWIM_VERSION, records: records, seq: from + count, total: total, more: from + count < total };
}

var SWIM_ELITE_SHEET = 'Elite καρέ';
var SWIM_ELITE_HEADERS = ['Καρέ', 'Στυλ', 'Φάση', 'Στάδιο', 'Αθλητής', 'Πηγή', 'Σχόλιο', 'Εικόνα (Drive)', 'Προστέθηκε'];
var SWIM_ELITE = { label: 0, style: 1, kind: 2, stage: 3, athlete: 4, source: 5, comment: 6, file: 7, added: 8 };

/** Υποφάκελος του "Swim Race Reports" (δημιουργείται την πρώτη φορά). */
function swimSubFolder_(name) {
  var parent = swimReportFolder_();
  var it = parent.getFoldersByName(name);
  return it.hasNext() ? it.next() : parent.createFolder(name);
}

/** Όνομα αρχείου χωρίς χαρακτήρες που μπερδεύουν το Drive ή τα URL. */
function swimSafeName_(s) {
  var name = String(s === null || s === undefined ? '' : s).replace(/[\\\/:*?"<>|#%\[\]\r\n\t]+/g, '_').replace(/\s+/g, ' ').trim();
  return (name || 'image').substring(0, 100);
}

/** Το id ενός αρχείου του Drive από id ή σύνδεσμο (…/file/d/<id>/view ή …?id=<id>). */
function swimDriveId_(v) {
  var s = String(v === null || v === undefined ? '' : v).trim();
  var m = s.match(/\/d\/([\w-]{20,})/) || s.match(/[?&]id=([\w-]{20,})/);
  if (m) return m[1];
  return /^[\w-]{20,}$/.test(s) ? s : '';
}

/** Εικόνα σε base64 (JPEG ή PNG) → αρχείο στον φάκελο. Με το ίδιο όνομα, το παλιό αρχείο πηγαίνει στον κάδο. */
function swimSaveImageFile_(folder, name, mime, data) {
  if (!data) throw new Error(swimT_('Λείπει η εικόνα.'));
  var type = /png/i.test(String(mime || '')) ? 'image/png' : 'image/jpeg';
  var bytes = Utilities.base64Decode(String(data));
  // Τα Google Sheets δέχονται εικόνες έως 2 MB (και έως 1 εκατ. pixel) πάνω από τα κελιά.
  if (bytes.length > 2 * 1024 * 1024) throw new Error(swimT_('Η εικόνα είναι μεγαλύτερη από 2 MB.'));
  var fileName = swimSafeName_(name) + (type === 'image/png' ? '.png' : '.jpg');
  var old = folder.getFilesByName(fileName);
  while (old.hasNext()) old.next().setTrashed(true);
  return folder.createFile(Utilities.newBlob(bytes, type, fileName));
}

/** Στιγμιότυπο της τεχνικής ανάλυσης: { raceId, snapshotId, mime, data } → { fileId }. */
function swimSaveSnapshot_(req) {
  var raceId = String(req.raceId || ''), snapId = String(req.snapshotId || '');
  if (!raceId || !snapId) throw new Error(swimT_('Λείπει το id του αγώνα ή του στιγμιότυπου.'));
  var file = swimSaveImageFile_(swimSubFolder_(SWIM_SNAPSHOT_FOLDER), raceId + '_' + snapId, req.mime, req.data);
  return { ok: true, version: SWIM_VERSION, snapshotId: snapId, fileId: file.getId(), url: file.getUrl() };
}

/**
 * Πολλές εικόνες ενός αγώνα μαζί (π.χ. τα γραφήματα του report από το Kinovea): { raceId, images: [{ id, mime, data }] } →
 * { files: [{ id, fileId } ή { id, error }] }. Κάθε εικόνα αντικαθιστά την προηγούμενη με το ίδιο id.
 */
function swimSaveImages_(req) {
  var raceId = String(req.raceId || '');
  var list = Array.isArray(req.images) ? req.images : [];
  if (!raceId || !list.length) throw new Error(swimT_('Λείπει το id του αγώνα ή οι εικόνες.'));
  if (list.length > 30) throw new Error(swimT_('Έως 30 εικόνες σε κάθε αποστολή.'));
  var folder = swimSubFolder_(SWIM_SNAPSHOT_FOLDER);
  var files = list.map(function (x) {
    var id = String(x && x.id || '');
    if (!/^[\w-]{1,60}$/.test(id)) return { id: id, error: swimT_('μη έγκυρο id εικόνας') };
    try {
      return { id: id, fileId: swimSaveImageFile_(folder, raceId + '_' + id, x.mime, x.data).getId() };
    } catch (e) {
      return { id: id, error: String(e && e.message ? e.message : e) };
    }
  });
  return { ok: true, version: SWIM_VERSION, files: files };
}

function swimEliteSheet_(ss) {
  var sh = ss.getSheetByName(SWIM_ELITE_SHEET);
  if (sh) return sh;
  sh = ss.insertSheet(SWIM_ELITE_SHEET);
  sh.getRange(1, 1, 1, SWIM_ELITE_HEADERS.length).setValues([SWIM_ELITE_HEADERS]).setFontWeight('bold').setBackground(SWIM_COLORS.header);
  sh.getRange(1, 1).setNote('Σύντομος τίτλος, π.χ. "Pan Zhanle – είσοδος στο νερό".');
  sh.getRange(1, 2).setNote('fs, bk, br, fly (ή ελεύθερο, ύπτιο, πρόσθιο, πεταλούδα).');
  sh.getRange(1, 3).setNote('Εκκίνηση ή Στροφή.');
  sh.getRange(1, 4).setNote('Το στάδιο της κίνησης, π.χ. Θέση ετοιμότητας, Αποδέσμευση, Πτήση, Είσοδος, Υποβρύχια, Έξοδος, Προσέγγιση, Περιστροφή, Επαφή, Αποκόλληση.');
  sh.getRange(1, 8).setNote('Η εικόνα στο Drive: σύνδεσμος (https://drive.google.com/file/d/…) ή id. Συμπληρώνεται μόνο του όταν το καρέ αποθηκεύεται από το Kinovea. ' +
    'Για δική σου εικόνα: ανέβασέ την στον φάκελο "' + SWIM_REPORT_FOLDER + '/' + SWIM_ELITE_FOLDER + '" και επικόλλησε εδώ τον σύνδεσμό της.');
  sh.setFrozenRows(1);
  [240, 60, 90, 160, 160, 200, 300, 330, 100].forEach(function (w, i) { sh.setColumnWidth(i + 1, w); });
  return sh;
}

function swimEliteKind_(v) {
  var s = swimNormText_(v);
  return s.indexOf('ΣΤΡΟΦ') === 0 || s.indexOf('TURN') === 0 ? 'turn' : 'start';
}

function swimEliteFrameFromRow_(row) {
  var fileId = swimDriveId_(row[SWIM_ELITE.file]);
  var label = String(row[SWIM_ELITE.label] === null || row[SWIM_ELITE.label] === undefined ? '' : row[SWIM_ELITE.label]).trim();
  if (!fileId || !label) return null;
  return {
    id: fileId, fileId: fileId, label: label, style: swimStyleCode_(row[SWIM_ELITE.style]) || '', kind: swimEliteKind_(row[SWIM_ELITE.kind]),
    stage: String(row[SWIM_ELITE.stage] || '').trim(), athlete: String(row[SWIM_ELITE.athlete] || '').trim(),
    source: String(row[SWIM_ELITE.source] || '').trim(), comment: String(row[SWIM_ELITE.comment] || '').trim()
  };
}

/** Η βιβλιοθήκη elite καρέ: [{ id, fileId, label, style, kind ('start'|'turn'), stage, athlete, source, comment }]. */
function swimEliteFrames_() {
  var sh = swimEliteSheet_(swimReportsSpreadsheet_());
  var last = sh.getLastRow();
  if (last < 2) return [];
  return sh.getRange(2, 1, last - 1, SWIM_ELITE_HEADERS.length).getValues()
    .map(swimEliteFrameFromRow_).filter(function (f) { return f; });
}

/** Νέο elite καρέ από το Kinovea: { frame: {label, style, kind, stage, athlete, source, comment}, mime, data }. */
function swimSaveEliteFrame_(req) {
  var f = req.frame || {};
  var label = String(f.label || '').trim();
  if (!label) throw new Error(swimT_('Το elite καρέ χρειάζεται τίτλο.'));
  var file = swimSaveImageFile_(swimSubFolder_(SWIM_ELITE_FOLDER), 'elite ' + Utilities.getUuid().substring(0, 8) + ' ' + label, req.mime, req.data);
  var row = [label, swimStyleCode_(f.style) || String(f.style || ''), f.kind === 'turn' ? 'Στροφή' : 'Εκκίνηση', String(f.stage || ''),
    String(f.athlete || ''), String(f.source || ''), String(f.comment || ''), 'https://drive.google.com/file/d/' + file.getId() + '/view',
    Utilities.formatDate(new Date(), Session.getScriptTimeZone(), 'dd/MM/yyyy')];
  var sh = swimEliteSheet_(swimReportsSpreadsheet_());
  var r = sh.getLastRow() + 1;
  if (r > sh.getMaxRows()) sh.insertRowsAfter(sh.getMaxRows(), r - sh.getMaxRows());
  sh.getRange(r, 1, 1, row.length).setValues([row]);
  return { ok: true, version: SWIM_VERSION, frame: swimEliteFrameFromRow_(row) };
}

/** Μια εικόνα για προεπισκόπηση στο Kinovea, μόνο από τα στιγμιότυπα ή τη βιβλιοθήκη elite καρέ. */
function swimGetImage_(req) {
  var id = swimDriveId_(req.fileId);
  if (!id) throw new Error(swimT_('Λείπει το id της εικόνας.'));
  var file = DriveApp.getFileById(id);
  if (!swimImageAllowed_(file, id)) throw new Error(swimT_('Η εικόνα δεν είναι στα στιγμιότυπα ή στη βιβλιοθήκη elite καρέ.'));
  var blob = file.getBlob();
  var bytes = blob.getBytes();
  if (bytes.length > 4 * 1024 * 1024) throw new Error(swimT_('Η εικόνα είναι πολύ μεγάλη για προεπισκόπηση (πάνω από 4 MB).'));
  return { ok: true, version: SWIM_VERSION, fileId: id, name: file.getName(), mime: blob.getContentType(), data: Utilities.base64Encode(bytes) };
}

function swimImageAllowed_(file, id) {
  var allowed = {};
  [SWIM_SNAPSHOT_FOLDER, SWIM_ELITE_FOLDER].forEach(function (name) {
    try { allowed[swimSubFolder_(name).getId()] = true; } catch (e) { /* χωρίς φάκελο */ }
  });
  var parents = file.getParents();
  while (parents.hasNext()) if (allowed[parents.next().getId()]) return true;
  return swimEliteFrames_().some(function (f) { return f.fileId === id; });
}

function swimOpenEliteFrames() {
  var ss = swimReportsSpreadsheet_();
  var sh = swimEliteSheet_(ss);
  var url = ss.getUrl() + '#gid=' + sh.getSheetId();
  var folder = '';
  try { folder = swimSubFolder_(SWIM_ELITE_FOLDER).getUrl(); } catch (e) { folder = ''; }
  var html = '<div style="font-family:Arial;font-size:13px;line-height:1.5">' +
    '<p><a href="' + url + '" target="_blank">Άνοιγμα του φύλλου "' + SWIM_ELITE_SHEET + '"</a>' +
    (folder ? ' · <a href="' + folder + '" target="_blank">φάκελος εικόνων</a>' : '') + '</p>' +
    '<p>Καρέ elite κολυμβητών για σύγκριση με τα στιγμιότυπα της τεχνικής ανάλυσης. Αποθηκεύονται από το Kinovea ' +
    '(Τεχνική ανάλυση → Elite καρέ → Αποθήκευση ως elite) ή με το χέρι: εικόνα στον φάκελο και σύνδεσμος στη στήλη "Εικόνα (Drive)".</p></div>';
  SpreadsheetApp.getUi().showModalDialog(HtmlService.createHtmlOutput(html).setWidth(480).setHeight(220), 'Elite καρέ');
}

function swimOpenBenchmarks() {
  var ss = swimReportsSpreadsheet_();
  var sh = swimBenchmarksSheet_(ss);
  var url = ss.getUrl() + '#gid=' + sh.getSheetId();
  var html = '<div style="font-family:Arial;font-size:13px;line-height:1.5">' +
    '<p><a href="' + url + '" target="_blank">Άνοιγμα του φύλλου "' + SWIM_BENCH_SHEET + '"</a></p>' +
    '<p>Πίνακες επιπέδων (Δεδομένα 2015–2024): εκκίνηση 0-15μ., στροφή τοίχος → 15μ. και στροφές της μικτής, ανά φύλο και αγώνισμα. ' +
    'Επικόλλησε τις γραμμές από το αρχείο επιπέδων: τα report δείχνουν σε ποιο επίπεδο είναι ο αθλητής.</p></div>';
  SpreadsheetApp.getUi().showModalDialog(HtmlService.createHtmlOutput(html).setWidth(480).setHeight(200), 'Επίπεδα');
}

// ---------------------------------------------------------------------------------------------
// Βιβλιοθήκη: οι αναλύσεις που έγιναν με το παλιό Excel (και τα PDF τους) ως αγώνες του συστήματος
//
// Το αρχείο "Βιβλιοθήκη αναλύσεων.json" (στον φάκελο "Swim Race Reports" του Drive) έχει έναν αγώνα ανά ανάλυση:
// χρόνους στα σημεία ελέγχου, χεριές ανά τμήμα και τιμές εκκίνησης / στροφών / τερματισμού όπως γράφτηκαν στο Excel,
// και ό,τι βρέθηκε στον έλεγχο (αντίγραφα φύλλων, διαφορετικές εκδόσεις, ύποπτοι χρόνοι).
//   1. "Φόρτωση για έλεγχο": φύλλο "Βιβλιοθήκη (έλεγχος)" με μία γραμμή ανά αγώνα και το ταίριασμα με το μητρώο.
//   2. Έλεγχος: μητρώο αθλητή, ενέργεια, διορθώσεις χρόνων (π.χ. "150=111.62"), elite αναφορά.
//   3. "Καταχώριση": οι επιλεγμένοι αγώνες μπαίνουν στο ευρετήριο και στο "Αναλύσεις Αγώνων", χωρίς φύλλο report
//      (το report φτιάχνεται όταν το ζητήσεις). Μετά φαίνονται στα PB του Kinovea και στις συγκρίσεις.
// ---------------------------------------------------------------------------------------------

var SWIM_LIBRARY_FILE = 'Βιβλιοθήκη αναλύσεων.json';
var SWIM_LIBRARY_SHEET = 'Βιβλιοθήκη (έλεγχος)';
var SWIM_LIB_HEADERS = ['Εισαγωγή', 'Ενέργεια', 'Κατάσταση', 'Αθλητής (αρχεία)', 'Αθλητής (μητρώο)', 'Μητρώο', 'Φύλο', 'Αγώνισμα',
  'Πισίνα', 'Διοργάνωση', 'Φάση', 'Ημερομηνία', 'Τελικός χρόνος', 'Elite αναφορά', 'Έλεγχος', 'Σημειώσεις', 'Πηγή',
  'Διορθώσεις χρόνων', 'Race ID'];
var SWIM_LIB = { on: 0, action: 1, status: 2, athlete: 3, regName: 4, regId: 5, gender: 6, event: 7, pool: 8, competition: 9,
  round: 10, date: 11, final: 12, elite: 13, check: 14, notes: 15, source: 16, fix: 17, id: 18 };
var SWIM_LIB_ACTIONS = ['Εισαγωγή', 'Χωρίς τους ύποπτους χρόνους', 'Παράλειψη'];
/** Στήλες που συμπληρώνει ο χρήστης: κρατιούνται όταν ξαναφορτώνεται το αρχείο. */
var SWIM_LIB_KEEP = ['on', 'action', 'regId', 'gender', 'competition', 'round', 'date', 'elite', 'fix'];

// ---- Ονόματα: ταίριασμα με το μητρώο (ίδιοι κανόνες με τον έλεγχο των αρχείων)

var SWIM_FIRST_NAMES = {
  'ΓΙΩΡΓΟΣ': 'ΓΕΩΡΓΙΟΣ', 'ΝΙΚΟΣ': 'ΝΙΚΟΛΑΟΣ', 'ΝΙΚΟΛΑΣ': 'ΝΙΚΟΛΑΟΣ', 'ΝΙΚΟΛΟΣ': 'ΝΙΚΟΛΑΟΣ', 'ΔΗΜΗΤΡΗΣ': 'ΔΗΜΗΤΡΙΟΣ', 'ΒΑΣΙΛΗΣ': 'ΒΑΣΙΛΕΙΟΣ',
  'ΒΑΓΓΕΛΗΣ': 'ΕΥΑΓΓΕΛΟΣ', 'ΑΝΤΩΝΗΣ': 'ΑΝΤΩΝΙΟΣ', 'ΜΙΧΑΛΗΣ': 'ΜΙΧΑΗΛ', 'ΓΙΑΝΝΗΣ': 'ΙΩΑΝΝΗΣ', 'ΚΩΣΤΑΣ': 'ΚΩΝΣΤΑΝΤΙΝΟΣ', 'ΘΑΝΑΣΗΣ': 'ΑΘΑΝΑΣΙΟΣ',
  'ΠΑΝΟΣ': 'ΠΑΝΑΓΙΩΤΗΣ', 'ΣΤΑΘΗΣ': 'ΕΥΣΤΑΘΙΟΣ', 'ΜΑΝΟΛΗΣ': 'ΕΜΜΑΝΟΥΗΛ', 'ΜΑΝΟΣ': 'ΕΜΜΑΝΟΥΗΛ', 'ΧΑΡΗΣ': 'ΧΑΡΑΛΑΜΠΟΣ', 'ΤΑΚΗΣ': 'ΠΑΝΑΓΙΩΤΗΣ',
  'ΝΙΚΟΛΕΤΤΑ': 'ΝΙΚΟΛΕΤΑ', 'ΜΑΡΙΛΕΙΑ': 'ΜΑΡΙΛΙΑ', 'ΚΩΝΣΤΑΝΤΙΝΑ': 'ΚΩΝΣΤΑΝΤΙΝΑ', 'ILIA': 'ILYA'
};

/** Λέξεις ενός ονόματος: κεφαλαία χωρίς τόνους, "Κων/νος" → ΚΩΝΣΤΑΝΤΙΝΟΣ, υποκοριστικά → επίσημο όνομα. */
function swimNameTokens_(name) {
  var s = swimNormText_(String(name || '').replace(/\([^)]*\)?/g, ' '));
  s = s.replace(/ΚΩΝ\s*\/\s*ΝΟΣ/g, 'ΚΩΝΣΤΑΝΤΙΝΟΣ').replace(/ΚΩΝ\s*\/\s*ΝΑ/g, 'ΚΩΝΣΤΑΝΤΙΝΑ');
  return s.replace(/[^A-ZΑ-Ω0-9]+/g, ' ').trim().split(' ').filter(function (t) { return t; })
    .map(function (t) { return SWIM_FIRST_NAMES[t] || t; });
}

/**
 * 2: ίδιες λέξεις (σε οποιαδήποτε σειρά), 1: συμβατά (το ένα όνομα έχει λιγότερα μικρά ονόματα ή αρχικά, π.χ. "Παπαδοπούλου Μ."),
 * 0: διαφορετικά. Πάντα χρειάζεται τουλάχιστον μία κοινή ολόκληρη λέξη (το επώνυμο).
 */
function swimNameMatch_(a, b) {
  var ta = swimNameTokens_(a), tb = swimNameTokens_(b);
  if (!ta.length || !tb.length) return 0;
  if (ta.slice().sort().join(' ') === tb.slice().sort().join(' ')) return 2;
  if (ta.length > tb.length) { var tmp = ta; ta = tb; tb = tmp; }
  var used = {}, full = 0;
  for (var i = 0; i < ta.length; i++) {
    var x = ta[i], hit = -1, j;
    for (j = 0; j < tb.length; j++) if (!used[j] && tb[j] === x) { hit = j; if (x.length >= 4) full++; break; }
    if (hit < 0 && x.length <= 2) for (j = 0; j < tb.length; j++) if (!used[j] && tb[j].indexOf(x) === 0) { hit = j; break; }
    if (hit < 0) return 0;
    used[hit] = true;
  }
  return full >= 1 ? 1 : 0;
}

/** Ευρετήριο του μητρώου ανά λέξη (≥ 4 γράμματα), για γρήγορο ταίριασμα. */
function swimRegistryIndex_(athletes) {
  var byToken = {}, byId = {};
  athletes.forEach(function (a) {
    byId[String(a.id)] = a;
    swimNameTokens_(a.name).forEach(function (t) {
      if (t.length < 4) return;
      (byToken[t] = byToken[t] || []).push(a);
    });
  });
  return { byToken: byToken, byId: byId, athletes: athletes };
}

/** { athlete, quality: 2|1, candidates: [...] } για τα ονόματα ενός αγώνα της βιβλιοθήκης (και το φύλο, αν είναι γνωστό). */
function swimMatchRegistry_(names, gender, reg) {
  var seen = {}, cand = [];
  names.forEach(function (n) {
    swimNameTokens_(n).forEach(function (t) {
      (reg.byToken[t] || []).forEach(function (a) { if (!seen[a.id]) { seen[a.id] = true; cand.push(a); } });
    });
  });
  var g = swimGenderCode_(gender);
  var scored = [];
  cand.forEach(function (a) {
    var ag = swimGenderCode_(a.gender);
    if (g && ag && g !== ag) return;
    var q = 0;
    names.forEach(function (n) { q = Math.max(q, swimNameMatch_(n, a.name)); });
    if (q > 0) scored.push({ a: a, q: q });
  });
  if (!scored.length) return { athlete: null, quality: 0, candidates: [] };
  var best = Math.max.apply(null, scored.map(function (s) { return s.q; }));
  var top = scored.filter(function (s) { return s.q === best; }).map(function (s) { return s.a; });
  return { athlete: top.length === 1 ? top[0] : null, quality: best, candidates: top };
}

// ---- Το αρχείο της βιβλιοθήκης

/** Το αρχείο JSON: στον φάκελο "Swim Race Reports" (ή όπου δείχνει το SWIM_LIBRARY_FILE_ID). */
function swimLibraryFile_(askIfMissing) {
  var props = swimProps_();
  var id = props.getProperty('SWIM_LIBRARY_FILE_ID');
  if (id) {
    try { return DriveApp.getFileById(id); } catch (e) { /* σβήστηκε: ξαναψάχνουμε */ }
  }
  var it = swimReportFolder_().getFilesByName(SWIM_LIBRARY_FILE);
  if (it.hasNext()) {
    var f = it.next();
    props.setProperty('SWIM_LIBRARY_FILE_ID', f.getId());
    return f;
  }
  if (!askIfMissing) return null;
  var ui = SpreadsheetApp.getUi();
  var res = ui.prompt('Βιβλιοθήκη αναλύσεων',
    'Δεν βρέθηκε το "' + SWIM_LIBRARY_FILE + '" στον φάκελο "' + SWIM_REPORT_FOLDER + '" του Drive.\n' +
    'Ανέβασέ το εκεί και ξαναδοκίμασε, ή επικόλλησε εδώ τον σύνδεσμο του αρχείου στο Drive:', ui.ButtonSet.OK_CANCEL);
  if (res.getSelectedButton() !== ui.Button.OK) return null;
  var fid = swimDriveId_(res.getResponseText());
  if (!fid) throw new Error('Δεν αναγνωρίστηκε σύνδεσμος του Drive.');
  var file = DriveApp.getFileById(fid);
  props.setProperty('SWIM_LIBRARY_FILE_ID', file.getId());
  return file;
}

/** { meta, races, byId } από το αρχείο. */
function swimLibraryRead_(file) {
  var data = JSON.parse(file.getBlob().getDataAsString('UTF-8'));
  if (!data || data.app !== 'kinovea-swim-library' || !Array.isArray(data.races))
    throw new Error('Το αρχείο δεν είναι αρχείο βιβλιοθήκης αναλύσεων του Kinovea.');
  var byId = {};
  data.races.forEach(function (r) { byId[String(r.id)] = r; });
  return { meta: data.meta || {}, races: data.races, byId: byId };
}

/** "100 fly", "4x100 medley relay", "100 fs σκέλος". */
function swimLibraryEventText_(r) {
  return r.distanceLabel + ' ' + (SWIM_STYLE_LABELS[r.style] || r.style) + (r.relay ? ' relay' : '') + (r.relayLeg ? ' σκέλος' : '');
}

function swimLibrarySheet_(ss) {
  var sh = ss.getSheetByName(SWIM_LIBRARY_SHEET);
  if (sh) return sh;
  sh = ss.insertSheet(SWIM_LIBRARY_SHEET);
  sh.getRange(1, 1, 1, SWIM_LIB_HEADERS.length).setValues([SWIM_LIB_HEADERS]).setFontWeight('bold').setBackground(SWIM_COLORS.header);
  var notes = {};
  notes[SWIM_LIB.on] = 'Τσεκαρισμένο: ο αγώνας μπαίνει στη βιβλιοθήκη με την "Καταχώριση".';
  notes[SWIM_LIB.action] = 'Εισαγωγή όπως είναι, χωρίς τους χρόνους που βρέθηκαν ύποπτοι (στήλη Έλεγχος), ή παράλειψη.';
  notes[SWIM_LIB.regId] = 'Ο αριθμός μητρώου (unique_id) του αθλητή. Συμπληρώθηκε όπου το όνομα ταίριαξε με το μητρώο· ' +
    'άλλαξέ τον αν χρειάζεται (το όνομα του μητρώου μπαίνει στην καταχώριση). Κενό: ο αγώνας μπαίνει με το όνομα των αρχείων.';
  notes[SWIM_LIB.gender] = 'Α ή Γ. Από το μητρώο ή από το Excel.';
  notes[SWIM_LIB.elite] = 'Τσεκαρισμένο: μπαίνει και στο φύλλο "Elite αναφορές" για σύγκριση (προτείνεται για ξένους αθλητές).';
  notes[SWIM_LIB.check] = 'Ό,τι χρειάζεται έλεγχο πριν την καταχώριση.';
  notes[SWIM_LIB.fix] = 'Διόρθωση χρόνων πριν την καταχώριση: απόσταση=χρόνος, π.χ. "150=111.62; 185=139.04". Κενός χρόνος σβήνει το σημείο: "150=".';
  Object.keys(notes).forEach(function (c) { sh.getRange(1, Number(c) + 1).setNote(notes[c]); });
  sh.setFrozenRows(1);
  sh.setFrozenColumns(4);
  [70, 170, 120, 210, 210, 90, 50, 120, 60, 230, 110, 90, 80, 70, 420, 360, 300, 170, 120].forEach(function (w, i) { sh.setColumnWidth(i + 1, w); });
  return sh;
}

function swimLibraryFormatTime_(t) {
  return t === null || t === undefined || t === '' ? '' : swimFormatTime_(Number(t));
}

/** Μενού: φόρτωση του αρχείου στο φύλλο ελέγχου (κρατά ό,τι έχει ήδη συμπληρωθεί ανά Race ID). */
function swimLibraryLoad() {
  var ui = SpreadsheetApp.getUi();
  var file = swimLibraryFile_(true);
  if (!file) return;
  var res = swimLibraryLoad_(file);
  ui.alert('Βιβλιοθήκη αναλύσεων',
    res.total + ' αγώνες στο φύλλο "' + SWIM_LIBRARY_SHEET + '".\n' +
    '• ' + res.matched + ' ταίριαξαν με το μητρώο\n' +
    '• ' + res.review + ' χρειάζονται έλεγχο (πορτοκαλί, στήλη "Έλεγχος")\n' +
    '• ' + res.foreign + ' ξένοι αθλητές (προτείνονται ως elite αναφορές)\n' +
    (res.already ? '• ' + res.already + ' είναι ήδη στη βιβλιοθήκη (δεν είναι τσεκαρισμένοι)\n' : '') +
    '\nΈλεγξε και μετά: Swim Analysis → Βιβλιοθήκη παλιών αναλύσεων → 2. Καταχώριση των επιλεγμένων.', ui.ButtonSet.OK);
}

function swimLibraryLoad_(file) {
  var lib = swimLibraryRead_(file);
  var ss = swimDataSpreadsheet_();
  var sh = swimLibrarySheet_(ss);
  var reg = swimRegistryIndex_(swimAthletes_().athletes);
  var index = swimIndexSheet_(swimReportsSpreadsheet_());
  var inIndex = {};
  var lastIdx = index.getLastRow();
  if (lastIdx >= 2) index.getRange(2, 1, lastIdx - 1, 1).getValues().forEach(function (r) { inIndex[String(r[0])] = true; });

  // ό,τι έχει ήδη συμπληρωθεί
  var kept = {};
  var last = sh.getLastRow();
  if (last >= 2) {
    sh.getRange(2, 1, last - 1, SWIM_LIB_HEADERS.length).getValues().forEach(function (row) {
      var id = String(row[SWIM_LIB.id] || '');
      if (id) kept[id] = row;
    });
  }

  var out = [], st = { total: 0, matched: 0, review: 0, foreign: 0, already: 0 };
  lib.races.forEach(function (r) {
    // παραλλαγές του ίδιου ονόματος (π.χ. "Κων/νος", αρχικά)· όχι τα ονόματα άλλων αθλητών από αντιγραμμένες κεφαλίδες
    var names = [r.athlete].concat((r.athleteVariants || []).filter(function (v) { return swimNameMatch_(v, r.athlete) > 0; }));
    var m = r.foreign || r.team ? { athlete: null, quality: 0, candidates: [] } : swimMatchRegistry_(names, r.gender, reg);
    var regChecks = [];
    if (!r.foreign && !r.team) {
      if (!m.athlete && m.candidates.length > 1)
        regChecks.push('Πολλοί αθλητές του μητρώου ταιριάζουν: ' + m.candidates.slice(0, 6).map(function (a) {
          return a.name + ' (' + a.id + (a.birthYear ? ', ' + a.birthYear : '') + ')'; }).join(' / ') + ' — γράψε το σωστό Μητρώο.');
      else if (!m.athlete) regChecks.push('Δεν βρέθηκε στο μητρώο: μπαίνει με το όνομα των αρχείων (ή γράψε το Μητρώο).');
      else if (m.quality === 1) regChecks.push('Ταίριασμα με το μητρώο από παραλλαγή του ονόματος: ' + m.athlete.name + '. Έλεγξε ότι είναι ο σωστός αθλητής.');
    }
    var g = swimGenderCode_(m.athlete && m.athlete.gender ? m.athlete.gender : r.gender);
    var already = !!inIndex[String(r.id)];
    var dflt = r.action === 'skip' ? 'Παράλειψη' : (r.action === 'dropSuspect' ? 'Χωρίς τους ύποπτους χρόνους' : 'Εισαγωγή');
    var source = (r.sources && r.sources.chosen) ? (r.sources.chosen.path ? r.sources.chosen.path + ' › ' + r.sources.chosen.sheet : 'PDF: ' + r.sources.chosen.pdf) : '';
    if (r.sources && r.sources.pdfs && r.sources.pdfs.length && r.sources.chosen && r.sources.chosen.path) source += ' (+ PDF)';
    var row = [];
    row[SWIM_LIB.on] = !already && r.action !== 'skip';
    row[SWIM_LIB.action] = dflt;
    row[SWIM_LIB.athlete] = r.athlete;
    row[SWIM_LIB.regName] = m.athlete ? m.athlete.name : '';
    row[SWIM_LIB.regId] = m.athlete ? m.athlete.id : '';
    row[SWIM_LIB.gender] = g === 'F' ? 'Γ' : (g === 'M' ? 'Α' : '');
    row[SWIM_LIB.event] = swimLibraryEventText_(r);
    row[SWIM_LIB.pool] = (r.pool || 50) + 'μ.';
    row[SWIM_LIB.competition] = r.competition || '';
    row[SWIM_LIB.round] = r.round || '';
    row[SWIM_LIB.date] = r.date || '';
    row[SWIM_LIB.final] = swimLibraryFormatTime_(r.final);
    row[SWIM_LIB.elite] = !!r.foreign;
    row[SWIM_LIB.notes] = (r.notes || []).join('\n');
    row[SWIM_LIB.source] = source;
    row[SWIM_LIB.fix] = '';
    row[SWIM_LIB.id] = r.id;
    var prev = kept[String(r.id)];
    if (prev) SWIM_LIB_KEEP.forEach(function (k) { row[SWIM_LIB[k]] = prev[SWIM_LIB[k]]; });
    var regId = String(row[SWIM_LIB.regId] === null || row[SWIM_LIB.regId] === undefined ? '' : row[SWIM_LIB.regId]).trim();
    var chosen = regId ? reg.byId[regId] : null;
    row[SWIM_LIB.regName] = chosen ? chosen.name : '';

    // ό,τι πρέπει να ελεγχθεί (χωρίς όσα έλυσε ήδη ο χρήστης: άλλο Μητρώο που υπάρχει στο φύλλο αθλητών, Φύλο)
    var checks = (r.flags || []).slice();
    if (regId && !chosen) checks.push('Ο αριθμός μητρώου ' + regId + ' δεν υπάρχει στο φύλλο αθλητών.');
    else if (!(chosen && regId !== String(m.athlete ? m.athlete.id : ''))) checks = checks.concat(regChecks);
    if (!String(row[SWIM_LIB.gender] || '').trim() && (r.foreign || r.team))
      checks.push('Συμπλήρωσε το Φύλο (Α ή Γ): χρειάζεται για τη σύγκριση με τις elite αναφορές.');
    row[SWIM_LIB.check] = checks.join('\n');
    row[SWIM_LIB.status] = already ? 'Στη βιβλιοθήκη' : (checks.length ? 'Έλεγχος' : 'Έτοιμο');
    for (var c = 0; c < SWIM_LIB_HEADERS.length; c++) if (row[c] === undefined || row[c] === null) row[c] = '';
    out.push(row);
    st.total++;
    if (regId) st.matched++;
    if (checks.length && !already) st.review++;
    if (r.foreign) st.foreign++;
    if (already) st.already++;
  });

  if (last >= 2) sh.getRange(2, 1, last - 1, SWIM_LIB_HEADERS.length).clearContent();
  // λιγότεροι αγώνες από την προηγούμενη φόρτωση: χωρίς κουτάκια στις γραμμές που περισσεύουν
  if (last > out.length + 1) sh.getRange(out.length + 2, 1, last - out.length - 1, SWIM_LIB_HEADERS.length).clearDataValidations();
  if (out.length) {
    if (sh.getMaxRows() < out.length + 1) sh.insertRowsAfter(sh.getMaxRows(), out.length + 1 - sh.getMaxRows());
    // κείμενο: αλλιώς το Sheets κάνει το "28.06" ή το "8.5.2026" ημερομηνία
    [SWIM_LIB.regId, SWIM_LIB.event, SWIM_LIB.date, SWIM_LIB.final, SWIM_LIB.fix].forEach(function (c) {
      sh.getRange(2, c + 1, out.length, 1).setNumberFormat('@');
    });
    sh.getRange(2, 1, out.length, SWIM_LIB_HEADERS.length).setValues(out);
    sh.getRange(2, SWIM_LIB.on + 1, out.length, 1).setDataValidation(SpreadsheetApp.newDataValidation().requireCheckbox().build());
    sh.getRange(2, SWIM_LIB.elite + 1, out.length, 1).setDataValidation(SpreadsheetApp.newDataValidation().requireCheckbox().build());
    sh.getRange(2, SWIM_LIB.action + 1, out.length, 1).setDataValidation(
      SpreadsheetApp.newDataValidation().requireValueInList(SWIM_LIB_ACTIONS, true).build());
    sh.getRange(2, SWIM_LIB.check + 1, out.length, 2).setWrap(true);
    var all = sh.getRange(2, 1, out.length, SWIM_LIB_HEADERS.length);
    var col = swimColLetter_(SWIM_LIB.status + 1);
    sh.setConditionalFormatRules([
      SpreadsheetApp.newConditionalFormatRule().whenFormulaSatisfied('=$' + col + '2="Έλεγχος"').setBackground('#FFF1DC').setRanges([all]).build(),
      SpreadsheetApp.newConditionalFormatRule().whenFormulaSatisfied('=LEFT($' + col + '2,5)="Στη β"').setBackground('#EEF2F6').setFontColor('#5B6B7B').setRanges([all]).build(),
      SpreadsheetApp.newConditionalFormatRule().whenFormulaSatisfied('=LEFT($' + col + '2,6)="Καταχω"').setBackground('#E6F4EA').setRanges([all]).build()
    ]);
  }
  var props = swimProps_();
  props.setProperty('SWIM_LIBRARY_FILE_ID', file.getId());
  return st;
}

/** "150=111.62; 185=139.04; 95=" → { 150: 111.62, 185: 139.04, 95: null }. */
function swimLibraryFixes_(text) {
  var out = {};
  String(text || '').split(/[;\n]+/).forEach(function (part) {
    var m = part.trim().match(/^(\d+(?:[.,]\d+)?)\s*[=:]\s*(.*)$/);
    if (!m) return;
    var d = Number(m[1].replace(',', '.'));
    var v = m[2].trim();
    out[d] = v === '' ? null : swimRefTime_(v.replace(',', '.'), v);
  });
  return out;
}

/** Ο αγώνας (όπως τον στέλνει το Kinovea) από την εγγραφή της βιβλιοθήκης και τη γραμμή του φύλλου ελέγχου. */
function swimLibraryRace_(rec, row, reg) {
  var regId = String(row[SWIM_LIB.regId] === null || row[SWIM_LIB.regId] === undefined ? '' : row[SWIM_LIB.regId]).trim();
  var a = regId ? reg.byId[regId] : null;
  if (regId && !a) throw new Error('ο αριθμός μητρώου ' + regId + ' δεν υπάρχει στο φύλλο αθλητών');
  var cps = (rec.checkpoints || []).map(function (c) { return { d: Number(c.d), t: Number(c.t) }; })
    .sort(function (x, y) { return x.d - y.d; });
  var strokes = {}, anyStrokes = false;
  Object.keys(rec.segmentStrokes || {}).forEach(function (k) {
    var n = swimNum_(rec.segmentStrokes[k]);
    if (isFinite(Number(k)) && n !== null && n >= 0) { strokes[Number(k)] = n; anyStrokes = true; }
  });
  var find = function (d) { for (var j = 0; j < cps.length; j++) if (Math.abs(cps[j].d - d) < 1e-9) return j; return -1; };
  // Σβήνει ένα σημείο. merge: οι χεριές του τμήματος πάνε στο επόμενο σημείο (το τμήμα μεγαλώνει, το σύνολο μένει).
  var removeAt = function (d, merge) {
    var i = find(d);
    if (i < 0) return;
    cps.splice(i, 1);
    // 2.15.0: το επόμενο τμήμα μεγάλωσε ως το προηγούμενο σημείο. Οι χεριές του όλες μόνο όταν είναι γνωστές και των δύο τμημάτων
    // (μια διόρθωση: άθροισμα)· χωρίς τις χεριές του σημείου (ύποπτες κι αυτές, ή καμία) οι δικές του είναι μέρος του: καμία, όχι
    // λίγες (η συχνότητα και το μήκος χεριάς του ρεκόρ έβγαιναν λάθος).
    if (!rec.strokesPer50 && i < cps.length) {
      var next = cps[i].d;
      if (merge && strokes[d] !== undefined && strokes[next] !== undefined) strokes[next] += strokes[d];
      else delete strokes[next];
    }
    delete strokes[d];
  };
  // Χωρίς τους ύποπτους χρόνους: φεύγουν και οι χεριές τους (γράφτηκαν μαζί, πιθανόν από το ίδιο αντιγραμμένο φύλλο).
  if (String(row[SWIM_LIB.action]) === SWIM_LIB_ACTIONS[1] && rec.drop && rec.drop.length) {
    rec.drop.forEach(function (d) { if (Number(d) !== Number(rec.distance)) removeAt(Number(d), false); });
  }
  var fixes = swimLibraryFixes_(row[SWIM_LIB.fix]);
  Object.keys(fixes).forEach(function (k) {
    var d = Number(k), v = fixes[k];
    if (v === null) { removeAt(d, true); return; }
    if (v === undefined || !(v > 0)) return;
    var i = find(d);
    if (i >= 0) cps[i].t = v; else cps.push({ d: d, t: v });
    cps.sort(function (x, y) { return x.d - y.d; });
  });
  var gender = String(row[SWIM_LIB.gender] || '');
  var race = {
    id: rec.id, kind: 'race', source: rec.origin === 'pdf' ? 'pdf' : 'excel',
    athlete: a ? a.name : rec.athlete, athleteId: a ? a.id : '', club: a ? a.club : '', category: a ? a.category : '', birthYear: a ? a.birthYear : '',
    gender: swimGenderCode_(gender) || swimGenderCode_(a ? a.gender : '') || rec.gender || '',
    style: rec.style, relay: !!rec.relay, distance: rec.distance, distanceLabel: rec.distanceLabel, pool: rec.pool || 50, poolUnit: 'm',
    competition: String(row[SWIM_LIB.competition] || rec.competition || ''), location: rec.location || '',
    round: String(row[SWIM_LIB.round] || rec.round || ''), date: String(row[SWIM_LIB.date] || rec.date || ''),
    checkpoints: cps, segmentStrokes: anyStrokes ? strokes : null, strokesPer50: !!rec.strokesPer50, manual: rec.manual || {},
    relayLeg: rec.relayLeg || '', dq: !!rec.dq, strokeRounding: 0, compare: { pb: 'auto' }
  };
  if (rec.foreign && rec.country) race.club = rec.country;
  return race;
}

/** Μενού: καταχώριση των τσεκαρισμένων γραμμών του φύλλου ελέγχου. */
function swimLibraryImport() {
  var ui = SpreadsheetApp.getUi();
  var file = swimLibraryFile_(true);
  if (!file) return;
  var res = swimLibraryImport_(file);
  ui.alert('Βιβλιοθήκη αναλύσεων',
    'Καταχωρίστηκαν ' + res.imported + ' αγώνες' + (res.updated ? ' (' + res.updated + ' ενημερώθηκαν)' : '') + '.\n' +
    (res.references ? 'Elite αναφορές: ' + res.references + '.\n' : '') +
    (res.errors.length ? '\nΔεν μπήκαν:\n' + res.errors.slice(0, 10).join('\n') + '\n' : '') +
    '\nΟι αγώνες φαίνονται στο "' + SWIM_SUMMARY_SHEET + '" και στα PB του Kinovea. ' +
    'Για report: επίλεξε γραμμές στο "' + SWIM_SUMMARY_SHEET + '" → Swim Analysis → Report για τις επιλεγμένες αναλύσεις.', ui.ButtonSet.OK);
}

function swimLibraryImport_(file) {
  var lib = swimLibraryRead_(file);
  var ss = swimDataSpreadsheet_();
  var sh = ss.getSheetByName(SWIM_LIBRARY_SHEET);
  if (!sh || sh.getLastRow() < 2) throw new Error('Πρώτα: Swim Analysis → Βιβλιοθήκη παλιών αναλύσεων → 1. Φόρτωση για έλεγχο.');
  var rows = sh.getRange(2, 1, sh.getLastRow() - 1, SWIM_LIB_HEADERS.length).getValues();
  var reg = swimRegistryIndex_(swimAthletes_().athletes);

  var reports = swimReportsSpreadsheet_();
  var index = swimIndexSheet_(reports);
  var idxRow = {};
  var lastIdx = index.getLastRow();
  if (lastIdx >= 2) index.getRange(2, 1, lastIdx - 1, 1).getValues().forEach(function (r, i) { idxRow[String(r[0])] = i + 2; });
  var summary = swimSummarySheet_(ss);
  var sumRow = {}, sumPdf = {};
  var lastSum = summary.getLastRow();
  if (lastSum >= 2) {
    summary.getRange(2, 1, lastSum - 1, SWIM_SUMMARY_HEADERS.length).getValues().forEach(function (r, i) {
      sumRow[String(r[SWIM_SUM.raceId])] = i + 2;
      sumPdf[String(r[SWIM_SUM.raceId])] = r[SWIM_SUM.pdf];
    });
  }

  var now = Utilities.formatDate(new Date(), Session.getScriptTimeZone(), 'dd/MM/yyyy HH:mm');
  var newIdx = [], newSum = [], refs = [], status = [], errors = [], daks = [];
  var res = { imported: 0, updated: 0, references: 0, errors: errors };
  rows.forEach(function (row, i) {
    if (row[SWIM_LIB.on] !== true || String(row[SWIM_LIB.action]) === SWIM_LIB_ACTIONS[2]) return;
    var id = String(row[SWIM_LIB.id] || '');
    var rec = lib.byId[id];
    if (!rec) { errors.push(row[SWIM_LIB.athlete] + ' ' + row[SWIM_LIB.event] + ': δεν υπάρχει στο αρχείο (' + id + ')'); return; }
    var race, analysis;
    try {
      race = swimNormalizeRace_(swimLibraryRace_(rec, row, reg));
      analysis = swimAnalyze_(race);
    } catch (e) {
      errors.push(row[SWIM_LIB.athlete] + ' ' + row[SWIM_LIB.event] + ': ' + (e && e.message ? e.message : e));
      return;
    }
    var raw = swimIndexCell_(race);
    var ft = analysis.summary.finalTime;
    var iv = [race.id, 'χωρίς report', race.athlete, race.athleteId, swimIndexEventLabel_(race), race.distanceLabel, race.round,
      race.competition, race.date, ft === null ? '' : ft, now, '', '', '', raw];
    if (idxRow[id]) {
      // ήδη στο ευρετήριο: ενημέρωση, το φύλλο report (αν υπάρχει) ξαναφτιάχνεται όταν ζητηθεί
      var old = index.getRange(idxRow[id], 1, 1, SWIM_INDEX_HEADERS.length).getValues()[0];
      iv[SWIM_IDX.link] = old[SWIM_IDX.link] || iv[SWIM_IDX.link];
      iv[SWIM_IDX.sheetId] = old[SWIM_IDX.sheetId];
      index.getRange(idxRow[id], 1, 1, iv.length).setValues([iv]);
      res.updated++;
    } else {
      newIdx.push(iv);
      idxRow[id] = -1;
    }
    var sv = swimSummaryValues_(race, analysis, swimKpisFromAnalysis_(analysis), '', sumPdf[id] || '');
    if (sumRow[id]) summary.getRange(sumRow[id], 1, 1, sv.length).setValues([sv]);
    else { newSum.push(sv); sumRow[id] = -1; }
    daks.push({ race: race, dak: analysis.summary.avgDak });
    if (row[SWIM_LIB.elite] === true) {
      var label = [race.athlete + (race.relayLeg ? ' (σκέλος)' : ''), [race.competition, race.round].filter(function (x) { return x; }).join(' ')]
        .filter(function (x) { return x; }).join(' – ');
      refs.push(swimReferenceFromRace_(race, label));
    }
    status.push([i, 'Καταχωρίστηκε ' + now]);
    res.imported++;
  });

  if (newIdx.length) {
    var start = index.getLastRow() + 1;
    if (index.getMaxRows() < start + newIdx.length - 1) index.insertRowsAfter(index.getMaxRows(), start + newIdx.length - 1 - index.getMaxRows());
    index.getRange(start, 1, newIdx.length, SWIM_INDEX_HEADERS.length).setValues(newIdx);
  }
  if (newSum.length) {
    var s0 = summary.getLastRow() + 1;
    if (summary.getMaxRows() < s0 + newSum.length - 1) summary.insertRowsAfter(summary.getMaxRows(), s0 + newSum.length - 1 - summary.getMaxRows());
    summary.getRange(s0, 1, newSum.length, SWIM_SUMMARY_HEADERS.length).setValues(newSum);
  }
  refs.forEach(function (ref) {
    try { swimSaveReference_(ref); res.references++; } catch (e) { errors.push(ref.name + ': ' + (e && e.message ? e.message : e)); }
  });
  // (2.30.0) Οι καταχωρισμένοι αγώνες στις ζώνες ΔΑΚ (όσοι μετρούν: όχι με χεριές ανά 50).
  if (SWIM_DAK_ZONES) {
    try { swimDakNoteMany_(reports, daks); } catch (e) { errors.push('Ζώνες ΔΑΚ: ' + (e && e.message ? e.message : e)); }
  }
  if (status.length) {
    var stCol = rows.map(function (r) { return [r[SWIM_LIB.status]]; });
    var onCol = rows.map(function (r) { return [r[SWIM_LIB.on] === true]; });
    status.forEach(function (s) { stCol[s[0]][0] = s[1]; onCol[s[0]][0] = false; });
    sh.getRange(2, SWIM_LIB.status + 1, rows.length, 1).setValues(stCol);
    sh.getRange(2, SWIM_LIB.on + 1, rows.length, 1).setValues(onCol);
  }
  return res;
}

/** Μενού: report (φύλλο) για τις γραμμές που είναι επιλεγμένες στο "Αναλύσεις Αγώνων" (π.χ. αγώνες της βιβλιοθήκης). */
function swimReportsSelected() {
  swimSelectedBulk_(false);
}

/** Νέο PDF (με τις σελίδες και τα γράμματα της τρέχουσας έκδοσης) για κάθε επιλεγμένη ανάλυση. */
function swimPdfsSelected() {
  swimSelectedBulk_(true);
}

/** Για τις επιλεγμένες γραμμές του «Αναλύσεις Αγώνων»: ξανά το report (και, με pdf, νέο PDF), ως ~4.5 λεπτά ανά εκτέλεση. */
function swimSelectedBulk_(pdf) {
  var ui = SpreadsheetApp.getUi();
  var ss = SpreadsheetApp.getActiveSpreadsheet();
  var sheet = ss.getActiveSheet();
  if (sheet.getName() !== SWIM_SUMMARY_SHEET) { ui.alert('Επίλεξε γραμμές στο φύλλο "' + SWIM_SUMMARY_SHEET + '" και ξαναδοκίμασε.'); return; }
  var rows = {};
  sheet.getActiveRangeList().getRanges().forEach(function (rg) {
    for (var r = rg.getRow(); r < rg.getRow() + rg.getNumRows(); r++) if (r >= 2) rows[r] = true;
  });
  var list = Object.keys(rows).map(Number).sort(function (a, b) { return a - b; });
  if (!list.length) { ui.alert('Επίλεξε γραμμές αγώνων (όχι την κεφαλίδα).'); return; }
  var t0 = Date.now(), done = 0, left = 0, failed = [];
  var reports = swimReportsSpreadsheet_();
  var index = swimIndexSheet_(reports);
  list.forEach(function (r) {
    if (Date.now() - t0 > 4.5 * 60 * 1000) { left++; return; }
    var id = String(sheet.getRange(r, SWIM_SUM.raceId + 1).getValue() || '').replace(/#[1-4]$/, '');
    var stored = id ? swimStoredRace_(id) : null;
    if (!stored) return;
    try {
      if (!pdf) index.getRange(stored.row, SWIM_IDX.layout + 1).setValue('');
      // Το report στη γλώσσα του αγώνα όπως κρατήθηκε (2.7.7), αλλιώς στα ελληνικά.
      var made = swimWithLang_(stored.race.lang, function () { return swimUpsertRace_(stored.race); });
      if (pdf) {
        var info = swimExportPdfs_(reports, made).pdf;
        swimSetSummaryPdf_(id, info.url);
        swimArchiveRaceReport_(stored.race, info, info.blob);
      }
      done++;
    } catch (e) {
      failed.push('γραμμή ' + r + ': ' + (e && e.message ? e.message : e));
    }
  });
  ui.alert((pdf ? 'PDF: ' : 'Report: ') + done + (left ? '. Έμειναν ' + left + ' (όριο χρόνου): ξαναδιάλεξέ τες και ξανατρέξε.' : '.') +
    (failed.length ? '\nΔεν έγιναν: ' + failed.join(' · ') : ''));
}

function swimOpenLibrary() {
  var ss = swimDataSpreadsheet_();
  var sh = ss.getSheetByName(SWIM_LIBRARY_SHEET);
  var file = null;
  try { file = swimLibraryFile_(false); } catch (e) { file = null; }
  var html = '<div style="font-family:Arial;font-size:13px;line-height:1.5">' +
    '<p>Οι αναλύσεις του παλιού Excel (και των PDF τους) ως αγώνες της εφαρμογής, για PB και συγκρίσεις.</p>' +
    '<ol><li>Ανέβασε το <b>' + SWIM_LIBRARY_FILE + '</b> στον φάκελο <b>' + SWIM_REPORT_FOLDER + '</b> του Drive' +
    (file ? ' <span style="color:#2e8b57">✔ βρέθηκε</span>' : '') + '.</li>' +
    '<li><b>1. Φόρτωση για έλεγχο</b>: φύλλο "' + SWIM_LIBRARY_SHEET + '" με έναν αγώνα ανά γραμμή.</li>' +
    '<li>Έλεγξε τις πορτοκαλί γραμμές (στήλη "Έλεγχος"), το Μητρώο, και διόρθωσε χρόνους αν θέλεις.</li>' +
    '<li><b>2. Καταχώριση των επιλεγμένων</b>.</li></ol>' +
    (sh ? '<p><a href="' + ss.getUrl() + '#gid=' + sh.getSheetId() + '" target="_blank">Άνοιγμα του φύλλου ελέγχου</a></p>' : '') + '</div>';
  SpreadsheetApp.getUi().showModalDialog(HtmlService.createHtmlOutput(html).setWidth(520).setHeight(300), 'Βιβλιοθήκη αναλύσεων');
}

// ---------------------------------------------------------------------------------------------
// (2.16.2) Ένα αρχείο αναλύσεων: έλεγχος και συγχώνευση
//
// Ως την 2.16.1, όταν το Google δεν άνοιγε για λίγο το αρχείο των αναλύσεων, το script έφτιαχνε νέο με το ίδιο όνομα και έγραφε από
// εκεί και πέρα σε αυτό: δύο αρχεία, οι νέες αναλύσεις χωρίς τις παλιές (PB, elite αναφορές, επίπεδα, πρόοδος των αξιολογήσεων).
// Τώρα δεν φτιάχνει ποτέ δεύτερο (swimReportsSpreadsheet_). Για όσα έγιναν ήδη δύο, από το Apps Script του KOE App (Εκτέλεση):
//   swimReportsFilesCheck: τι υπάρχει και τι θα γίνει (μόνο διαβάζει).
//   swimReportsFilesMerge: όλα στο πρώτο αρχείο (το αρχικό, swimSortReportsFiles_). Οι αναλύσεις του άλλου ξαναφτιάχνονται εκεί από τα
//     δεδομένα τους (όπως η «Επαναδημιουργία», με τη σειρά που έγιναν, με όλες τις συγκρίσεις), οι σύνδεσμοι του «Αναλύσεις Αγώνων»
//     πάνε εκεί, μπαίνουν οι γραμμές που λείπουν από τη μάθηση, τις elite αναφορές, τα elite καρέ και τα επίπεδα, και το Kinovea
//     γράφει από εκεί και πέρα σε αυτό. Στο τέλος το άλλο αρχείο μετονομάζεται σε «… – παλιό (συγχωνεύτηκε …)»: δεν σβήνεται. Με
//     πολλές αναλύσεις σταματά πριν από το όριο των 6 λεπτών του Google και λέει να τρέξει ξανά: συνεχίζει από εκεί που έμεινε.
// ---------------------------------------------------------------------------------------------

/** Μετά από τόσα ms η συγχώνευση δεν αρχίζει άλλη ανάλυση (το Google σταματά κάθε εκτέλεση στα 6 λεπτά). */
var SWIM_MERGE_BUDGET_MS = 240000;
var SWIM_MERGE_TITLE = 'Αρχείο αναλύσεων';

/** Τι υπάρχει: τα αρχεία με το όνομα των αναφορών, ποιο κρατιέται και τι θα μεταφερθεί. Μόνο διαβάζει. */
function swimReportsFilesCheck() {
  var plan = swimMergePlan_();
  var text = swimMergePlanText_(plan);
  swimSay_(SWIM_MERGE_TITLE + ': έλεγχος', text);
  return text;
}

/** Η συγχώνευση (δες πάνω). Τρέχει ξανά όσες φορές χρειαστεί: ό,τι μεταφέρθηκε ήδη δεν ξαναγίνεται. */
function swimReportsFilesMerge() {
  var started = Date.now();
  var title = SWIM_MERGE_TITLE + ': συγχώνευση';
  var lock = LockService.getScriptLock();
  try {
    lock.waitLock(30000);
  } catch (e) {
    var busy = 'Το Kinovea γράφει αυτή τη στιγμή στο φύλλο. Ξανατρέξε τη swimReportsFilesMerge σε ένα λεπτό.';
    swimSay_(title, busy);
    return busy;
  }
  try {
    var plan = swimMergePlan_();
    if (plan.error || !plan.target) {
      var why = swimMergePlanText_(plan);
      swimSay_(title, why);
      return why;
    }
    var target = plan.target;
    // Πρώτα η ρύθμιση: από εδώ και πέρα το Kinovea γράφει στο αρχείο που μένει (και όσο τρέχει η συγχώνευση).
    var moved = plan.current !== target.id;
    if (moved) {
      swimProps_().setProperty('SWIM_REPORTS_SPREADSHEET_ID', target.id);
      swimNoteReportsChange_(plan.current, target.id, plan.sources.length ? 'συγχώνευση' : 'ρύθμιση στο μόνο αρχείο');
    }
    SWIM_REPORTS_OPEN_ = { id: target.id, ss: target.ss };
    if (!plan.sources.length) {
      var one = 'Ένα αρχείο αναλύσεων (' + swimCount_(target.count, 'ανάλυση', 'αναλύσεις') + '): τίποτα για συγχώνευση.' +
        (moved ? ' Η ρύθμιση SWIM_REPORTS_SPREADSHEET_ID δείχνει τώρα σε αυτό.' : '') + '\n' + target.url;
      swimSay_(title, one);
      return one;
    }

    var aux = swimMergeAux_(plan);
    var done = 0, failed = [];
    for (var i = 0; i < plan.todo.length; i++) {
      if (done + failed.length > 0 && Date.now() - started > SWIM_MERGE_BUDGET_MS) break;
      var item = plan.todo[i];
      try {
        swimMergeItem_(target.ss, item);
        done++;
      } catch (err) {
        failed.push({ item: item, error: String(err && err.message ? err.message : err) });
      }
      try { SpreadsheetApp.flush(); } catch (e2) { /* τίποτα να γραφτεί */ }
    }
    var left = plan.todo.length - done - failed.length;

    var renamed = [];
    if (!left && !failed.length) {
      var stamp = Utilities.formatDate(new Date(), Session.getScriptTimeZone(), 'dd/MM/yyyy');
      plan.sources.forEach(function (src) {
        var name = SWIM_REPORTS_TITLE + ' – παλιό (συγχωνεύτηκε ' + stamp + ')';
        src.ss.rename(name);
        renamed.push(name);
      });
    }

    var lines = [];
    var now = swimReportsFileInfo_(target.ss, target.file);
    lines.push('Μένει: «' + target.name + '» – τώρα ' + swimCount_(now.count, 'ανάλυση', 'αναλύσεις') + ' (' + swimCount_(now.races, 'αγώνας', 'αγώνες') + ', ' +
      swimCount_(now.trainings, 'τεχνική', 'τεχνικές') + ').');
    lines.push(target.url);
    lines.push('Το Kinovea γράφει από τώρα σε αυτό.');
    lines.push('');
    lines.push('Αναλύσεις από ' + (plan.sources.length === 1 ? 'το άλλο αρχείο' : 'τα άλλα αρχεία') + ': ' + done + (done === 1 ? ' μεταφέρθηκε' : ' μεταφέρθηκαν') +
      ' τώρα' + (plan.same ? ', ' + plan.same + ' ήταν ήδη εδώ' : '') + (left ? ', ' + left + (left === 1 ? ' απομένει' : ' απομένουν') : '') + '.');
    failed.forEach(function (f) { lines.push('  Δεν έγινε: ' + swimMergeItemLabel_(f.item) + ' – ' + f.error); });
    plan.skipped.forEach(function (s) { lines.push('  Δεν διαβάζεται (έμεινε μόνο στο παλιό αρχείο): ' + swimMergeItemLabel_(s)); });
    var auxText = swimMergeAuxText_(aux);
    if (auxText) lines.push(auxText);
    lines.push('');
    if (left) {
      lines.push('ΣΥΝΕΧΕΙΑ: ' + (left === 1 ? 'απομένει 1' : 'απομένουν ' + left) + '. Τρέξε ξανά τη swimReportsFilesMerge (το Google σταματά κάθε εκτέλεση στα 6 λεπτά).');
    } else if (failed.length) {
      lines.push('Κάποιες δεν έγιναν: τρέξε ξανά τη swimReportsFilesMerge· αν μείνουν, πες μου τι γράφει εδώ.');
    } else {
      lines.push('ΤΕΛΟΣ. ' + (renamed.length === 1 ? 'Το άλλο αρχείο μετονομάστηκε' : 'Τα άλλα αρχεία μετονομάστηκαν') + ' σε «' + renamed[0] +
        '» (δεν σβήστηκε τίποτα· μπορείς να το σβήσεις όταν θέλεις).');
    }
    var text = lines.join('\n');
    swimSay_(title, text);
    return text;
  } finally {
    lock.releaseLock();
  }
}

/**
 * Το σχέδιο της συγχώνευσης: files (τα αρχεία, πρώτο αυτό που μένει), target (αυτό που μένει), sources (τα άλλα),
 * todo (οι αναλύσεις των άλλων που λείπουν από το target ή είναι νεότερες, με τη σειρά που ενημερώθηκαν), same (όσες είναι ήδη
 * στο target, ίδιες ή νεότερες), skipped (όσες δεν διαβάζονται), current (η ρύθμιση: πού γράφει τώρα το Kinovea), error.
 */
function swimMergePlan_() {
  var props = swimProps_();
  var plan = { current: props.getProperty('SWIM_REPORTS_SPREADSHEET_ID') || '', files: [], unopened: [], target: null, sources: [],
    todo: [], same: 0, skipped: [], error: '', log: swimReportsLog_() };
  if (props.getProperty('SWIM_REPORTS_MODE') === 'same') {
    plan.error = 'Οι αναλύσεις μπαίνουν στο ίδιο το KOE App (SWIM_REPORTS_MODE = same): δεν υπάρχει χωριστό αρχείο αναλύσεων.';
    return plan;
  }
  // Μόνο από το project της σύνδεσης με το Kinovea (KOE App): ένα άλλο (π.χ. το Swim Analytics) έχει δικές του ρυθμίσεις.
  if (!props.getProperty('SWIM_TOKEN')) {
    plan.error = 'Τρέξε το από το Apps Script του KOE App (το project με τη σύνδεση του Kinovea), όχι από άλλο project.';
    return plan;
  }
  var found = swimReportsFiles_();
  // Το αρχείο της ρύθμισης και όταν έχει άλλο όνομα (π.χ. μετονομάστηκε).
  if (plan.current && !found.list.some(function (f) { return f.id === plan.current; }) &&
      !found.unopened.some(function (f) { return f.id === plan.current; })) {
    var opened = swimTryOpen_(plan.current);
    var file = null;
    try { file = DriveApp.getFileById(plan.current); } catch (e) { file = null; }
    if (opened.ss) found.list.push(swimReportsFileInfo_(opened.ss, file));
    else found.unopened.push({ id: plan.current, error: opened.error });
    swimSortReportsFiles_(found.list);
  }
  plan.files = found.list;
  plan.unopened = found.unopened;
  if (found.unopened.length) {
    plan.error = 'Δεν άνοιξαν αυτή τη στιγμή: ' + found.unopened.map(function (f) { return f.id + ' (' + f.error + ')'; }).join(', ') +
      '. Ξανατρέξε σε λίγο (χωρίς όλα τα αρχεία δεν γίνεται συγχώνευση).';
    return plan;
  }
  if (!found.list.length) {
    plan.error = 'Δεν βρέθηκε αρχείο με το όνομα «' + SWIM_REPORTS_TITLE + '».';
    return plan;
  }
  plan.target = found.list[0];
  plan.sources = found.list.slice(1);

  var have = {};
  plan.target.rows.forEach(function (r) { if (!have[r.id] || r.key > have[r.id].key) have[r.id] = r; });
  var pick = {};
  plan.sources.forEach(function (src) {
    src.rows.forEach(function (r) {
      var t = have[r.id];
      if (t && (t.key >= r.key || !r.hasSheet)) { plan.same++; return; }
      var item = { src: src, id: r.id, row: r.row, values: r.values, stamp: r.stamp, key: r.key, hasSheet: r.hasSheet, training: r.training,
        newer: !!t, race: null };
      if (r.hasSheet) {
        try { item.race = JSON.parse(swimIndexText_(r.values[SWIM_IDX.json])); } catch (e) { item.race = null; }
        if (!item.race || typeof item.race !== 'object') { plan.skipped.push(item); return; }
      }
      // Ίδια ανάλυση σε δύο από τα άλλα αρχεία: η νεότερη.
      if (pick[r.id] && pick[r.id].key >= r.key) { plan.same++; return; }
      if (pick[r.id]) plan.same++;
      pick[r.id] = item;
    });
  });
  plan.todo = Object.keys(pick).map(function (k) { return pick[k]; });
  plan.todo.sort(function (a, b) { return a.key - b.key || (a.src.created - b.src.created) || a.row - b.row; });
  plan.aux = swimMergeAux_(plan, true);
  return plan;
}

/** «Φύλλο (Race ID)» μιας ανάλυσης για τα μηνύματα. */
function swimMergeItemLabel_(item) {
  var link = item.values ? item.values[SWIM_IDX.link] : '';
  var name = String(link === null || link === undefined ? '' : link);
  var m = /HYPERLINK\("[^"]*"\s*[,;]\s*"((?:[^"]|"")*)"\)/i.exec(name);
  if (m) name = m[1].replace(/""/g, '"');
  // Ο σύνδεσμος δείχνει σφάλμα (#ERROR!: ρυθμίσεις με «;») ή δεν υπάρχει: ο αθλητής και το αγώνισμα.
  if (!name || name === '0' || /^#/.test(name) || name === 'χωρίς report')
    name = item.values ? [item.values[2], item.values[SWIM_IDX.event]].map(function (v) { return String(v === null || v === undefined ? '' : v).trim(); })
      .filter(function (v) { return v; }).join(' – ') : '';
  return (name ? name + ' ' : '') + '(' + item.id + ', ' + (item.stamp || 'χωρίς ημερομηνία') + ')';
}

/**
 * Μία ανάλυση στο target: με φύλλο report, ξαναφτιάχνεται από τα δεδομένα της (όπως η «Επαναδημιουργία», χωρίς PDF· γράφει και το
 * ευρετήριο, τις αξιολογήσεις και τη γραμμή του «Αναλύσεις Αγώνων» με τον σύνδεσμο εδώ)· χωρίς φύλλο (π.χ. από τη βιβλιοθήκη),
 * μόνο η γραμμή του ευρετηρίου.
 */
function swimMergeItem_(ss, item) {
  var index = swimIndexSheet_(ss);
  var row = swimIndexRow_(index, item.id);
  if (!item.hasSheet) {
    var values = item.values.slice(0, SWIM_INDEX_HEADERS.length);
    while (values.length < SWIM_INDEX_HEADERS.length) values.push('');
    values[SWIM_IDX.link] = '';
    values[SWIM_IDX.sheetId] = '';
    var r = row || index.getLastRow() + 1;
    swimEnsureRows_(index, r);
    index.getRange(r, 1, 1, values.length).setValues([values]);
    swimTouchIndexStamp_();
    return;
  }
  // Υπάρχει ήδη εδώ (παλιότερη): ξαναφτιάχνεται όλο το φύλλο της.
  if (row) index.getRange(row, SWIM_IDX.layout + 1).setValue('');
  var race = item.race;
  swimWithLang_(race.lang, function () { return swimUpsertRace_(race, { pdf: false }); });
}

/**
 * Οι γραμμές που λείπουν από το target στα φύλλα που δεν είναι αναλύσεις: μάθηση (με το id της απάντησης, με νέο αύξοντα), elite
 * αναφορές (ανά αναφορά: η πρώτη γραμμή της και όσες ακολουθούν χωρίς όνομα· μία αναφορά ανά Race ID, όπως η swimSaveReference_),
 * elite καρέ και επίπεδα (ίδια γραμμή). dryRun: μόνο μετρά. { learning, references, frames, bench, other: [ονόματα φύλλων των άλλων
 * αρχείων που δεν μεταφέρονται] }.
 */
function swimMergeAux_(plan, dryRun) {
  var out = { learning: 0, techLearning: 0, references: 0, frames: 0, bench: 0, other: [] };
  if (!plan.target) return out;
  var tss = plan.target.ss;
  var known = {};
  // (2.30.0) Οι ζώνες ΔΑΚ δεν μεταφέρονται: κάθε ανάλυση που μεταφέρεται γράφει τον ΔΑΚ της στις ζώνες του target (swimUpsertRace_).
  [SWIM_INDEX_SHEET, SWIM_EVALS_SHEET, SWIM_LEARNING_SHEET, SWIM_TECH_LEARNING_SHEET, SWIM_REFERENCES_SHEET, SWIM_ELITE_SHEET, SWIM_BENCH_SHEET,
    SWIM_LIBRARY_SHEET, SWIM_DAK_SHEET]
    .forEach(function (n) { known[n] = true; });
  var rowsOf = function (sh) {
    if (!sh || sh.getLastRow() < 2) return [];
    return sh.getRange(2, 1, sh.getLastRow() - 1, Math.max(1, sh.getLastColumn())).getValues();
  };
  var cellText = function (v) {
    return Object.prototype.toString.call(v) === '[object Date]' ? String(v.getTime()) : String(v === null || v === undefined ? '' : v).trim();
  };
  var keyOf = function (rows) {
    return rows.map(function (row) {
      var cells = row.map(cellText);
      while (cells.length && cells[cells.length - 1] === '') cells.pop();
      return cells.join('\u0001');
    }).join('\u0002');
  };
  // Οι ομάδες γραμμών: μία αναφορά (blocks) ή μία γραμμή.
  var groupsOf = function (rows, blocks) {
    var out2 = [];
    rows.forEach(function (row) {
      var empty = row.every(function (v) { return cellText(v) === ''; });
      if (empty) return;
      if (blocks && out2.length && !cellText(row[SWIM_REF.name])) out2[out2.length - 1].rows.push(row);
      else out2.push({ rows: [row] });
    });
    out2.forEach(function (g) {
      g.key = keyOf(g.rows);
      g.raceId = blocks ? cellText(g.rows[0][SWIM_REF.raceId]) : '';
    });
    return out2;
  };
  var append = function (sh, rows) {
    var width = 0;
    rows.forEach(function (r) { width = Math.max(width, r.length); });
    var at = sh.getLastRow() + 1;
    swimEnsureRows_(sh, at + rows.length - 1);
    sh.getRange(at, 1, rows.length, width).setValues(rows.map(function (r) {
      var x = r.slice();
      while (x.length < width) x.push('');
      return x;
    }));
    return at;
  };
  var plain = [
    { name: SWIM_REFERENCES_SHEET, key: 'references', blocks: true, make: function () { return swimReferencesSheet_(tss); } },
    { name: SWIM_ELITE_SHEET, key: 'frames', blocks: false, make: function () { return swimEliteSheet_(tss); } },
    { name: SWIM_BENCH_SHEET, key: 'bench', blocks: false, make: function () { return swimBenchmarksSheet_(tss); } }
  ];
  plan.sources.forEach(function (src) {
    var reportIds = {};
    src.rows.forEach(function (r) { if (r.hasSheet) reportIds[String(r.values[SWIM_IDX.sheetId]).trim()] = true; });
    src.ss.getSheets().forEach(function (sh) {
      var n = sh.getName();
      if (known[n] || reportIds[String(sh.getSheetId())]) return;
      if (sh.getLastRow() < 1) return;
      out.other.push(n);
    });

    // Μάθηση (των σημαδιών και, 2.16.5, της τεχνικής): οι απαντήσεις με id που δεν υπάρχει, στο τέλος με νέο αύξοντα (τα Kinovea τις
    // ζητούν από τον αύξοντα).
    [{ name: SWIM_LEARNING_SHEET, key: 'learning' }, { name: SWIM_TECH_LEARNING_SHEET, key: 'techLearning' }].forEach(function (ln) {
      var learnRows = rowsOf(src.ss.getSheetByName(ln.name));
      if (!learnRows.length) return;
      var seen = {};
      rowsOf(tss.getSheetByName(ln.name)).forEach(function (r) { seen[cellText(r[1])] = true; });
      var add = [];
      learnRows.forEach(function (r) {
        var id = cellText(r[1]);
        if (!id || seen[id]) return;
        seen[id] = true;
        add.push(r);
      });
      out[ln.key] += add.length;
      if (add.length && !dryRun) {
        var tl = swimLearningSheet_(true, ln.name);
        var last = tl.getLastRow();
        var seq = Math.max(0, last - 1);
        var rows = add.map(function (r) {
          seq++;
          return [seq, cellText(r[1]), cellText(r[2]), cellText(r[3]), cellText(r[4]), cellText(r[5])];
        });
        swimEnsureRows_(tl, last + rows.length);
        tl.getRange(last + 1, 2, rows.length, SWIM_LEARNING_HEADERS.length - 1).setNumberFormat('@');
        tl.getRange(last + 1, 1, rows.length, SWIM_LEARNING_HEADERS.length).setValues(rows);
      }
    });

    // Elite αναφορές, elite καρέ, επίπεδα: ό,τι δεν υπάρχει ίδιο. Μια αναφορά με Race ID που υπάρχει με άλλους χρόνους: η νεότερη, του
    // άλλου αρχείου (εκεί γράφτηκε μετά τη διάσπαση).
    plain.forEach(function (p) {
      var sgroups = groupsOf(rowsOf(src.ss.getSheetByName(p.name)), p.blocks);
      if (!sgroups.length) return;
      var tsh = tss.getSheetByName(p.name);
      var have = {}, ids = {};
      groupsOf(rowsOf(tsh), p.blocks).forEach(function (g) { have[g.key] = true; if (g.raceId) ids[g.raceId] = true; });
      sgroups.forEach(function (g) {
        if (have[g.key]) return;
        have[g.key] = true;
        out[p.key]++;
        if (dryRun) return;
        tsh = tsh || p.make();
        if (g.raceId && ids[g.raceId]) swimDeleteReferenceBlock_(tsh, g.raceId);
        if (p.blocks) {
          var at = tsh.getLastRow() + 1;
          swimEnsureRows_(tsh, at + g.rows.length - 1);
          // Κείμενο στην απόσταση, την πισίνα και τον χρόνο, όπως η swimSaveReference_ (το 1:02.35 και το 4x100 μένουν όπως είναι).
          [SWIM_REF.distance, SWIM_REF.pool, SWIM_REF.t].forEach(function (c) { tsh.getRange(at, c + 1, g.rows.length, 1).setNumberFormat('@'); });
        }
        append(tsh, g.rows);
        if (g.raceId) ids[g.raceId] = true;
      });
    });
  });
  return out;
}

/** Ώστε να υπάρχει η γραμμή last στο φύλλο (μια περιοχή πέρα από τις γραμμές του φύλλου δεν γράφεται). */
function swimEnsureRows_(sh, last) {
  var max = sh.getMaxRows();
  if (last > max) sh.insertRowsAfter(max, last - max);
}

function swimMergeAuxText_(aux) {
  if (!aux) return '';
  var parts = [];
  if (aux.learning) parts.push('μάθηση Kinovea +' + aux.learning);
  if (aux.techLearning) parts.push('μάθηση τεχνικής +' + aux.techLearning);
  if (aux.references) parts.push('elite αναφορές +' + aux.references);
  if (aux.frames) parts.push('elite καρέ +' + aux.frames);
  if (aux.bench) parts.push('επίπεδα +' + aux.bench);
  var text = parts.length ? 'Άλλα φύλλα: ' + parts.join(', ') + '.' : '';
  if (aux.other && aux.other.length)
    text += (text ? '\n' : '') + 'Φύλλα του άλλου αρχείου που δεν μεταφέρονται (μένουν εκεί): ' + aux.other.join(', ') + '.';
  return text;
}

/** Το κείμενο του ελέγχου: τα αρχεία, ποιο μένει, τι θα μεταφερθεί και τι να τρέξεις. */
function swimMergePlanText_(plan) {
  var lines = [];
  var date = function (ms) { return ms ? Utilities.formatDate(new Date(ms), Session.getScriptTimeZone(), 'dd/MM/yyyy HH:mm') : '–'; };
  if (plan.files.length || plan.unopened.length)
    lines.push('Αρχεία «' + SWIM_REPORTS_TITLE + '»: ' + (plan.files.length + plan.unopened.length) + '.');
  plan.files.forEach(function (f, i) {
    lines.push('');
    lines.push((i + 1) + ') ' + swimCount_(f.count, 'ανάλυση', 'αναλύσεις') + ' (' + swimCount_(f.races, 'αγώνας', 'αγώνες') + ', ' +
      swimCount_(f.trainings, 'τεχνική', 'τεχνικές') + (f.noSheet ? ', ' + f.noSheet + ' χωρίς φύλλο' : '') + '), ' + swimCount_(f.sheets, 'φύλλο', 'φύλλα') +
      '· ενημερώσεις ' + (f.first || '–') + ' έως ' + (f.last || '–') +
      '· φτιάχτηκε ' + date(f.created) + (f.locale ? '· ρυθμίσεις ' + f.locale : '') + (f.name !== SWIM_REPORTS_TITLE ? '· όνομα «' + f.name + '»' : ''));
    lines.push('   ' + f.url);
    if (f.locale && !swimCommaLocale_(f.locale))
      lines.push('   ⚠ Με τις ρυθμίσεις ' + f.locale + ' οι τύποι του script βγαίνουν #ERROR! (θέλουν «;»): Αρχείο → Ρυθμίσεις → Τοπικές ρυθμίσεις, π.χ. Ηνωμένο Βασίλειο.');
    var tags = [];
    if (f.id === plan.current) tags.push('ΕΔΩ γράφει τώρα το Kinovea');
    if (plan.target && f.id === plan.target.id) tags.push(plan.sources.length ? 'ΜΕΝΕΙ: εδώ θα μαζευτούν όλα' : 'το αρχείο των αναλύσεων');
    else if (plan.target) tags.push('θα μεταφερθεί στο αρχείο 1 και θα μετονομαστεί σε «… – παλιό»');
    if (tags.length) lines.push('   → ' + tags.join(' · '));
  });
  if (plan.current && !plan.files.some(function (f) { return f.id === plan.current; }) &&
      !plan.unopened.some(function (f) { return f.id === plan.current; }))
    lines.push('Η ρύθμιση SWIM_REPORTS_SPREADSHEET_ID δείχνει αρχείο που δεν βρέθηκε: ' + plan.current);
  if (!plan.current) lines.push('Δεν υπάρχει ρύθμιση SWIM_REPORTS_SPREADSHEET_ID.');
  if (plan.error) {
    lines.push('');
    lines.push(plan.error);
    return lines.join('\n');
  }
  lines.push('');
  if (!plan.sources.length) {
    lines.push(plan.current === plan.target.id ? 'Ένα αρχείο μόνο: όλα εντάξει, δεν χρειάζεται συγχώνευση.'
      : 'Ένα αρχείο, αλλά η ρύθμιση δεν δείχνει σε αυτό: η swimReportsFilesMerge θα τη διορθώσει.');
  } else {
    var races = plan.todo.filter(function (t) { return !t.training; }).length;
    var newer = plan.todo.filter(function (t) { return t.newer; }).length;
    lines.push('Θα μεταφερθούν στο αρχείο 1: ' + swimCount_(plan.todo.length, 'ανάλυση', 'αναλύσεις') + ' (' + swimCount_(races, 'αγώνας', 'αγώνες') + ', ' +
      swimCount_(plan.todo.length - races, 'τεχνική', 'τεχνικές') +
      (newer ? '· ' + (newer === 1 ? '1 υπάρχει και στο αρχείο 1 αλλά εδώ είναι νεότερη' : newer + ' υπάρχουν και στο αρχείο 1 αλλά εδώ είναι νεότερες') : '') + ')' +
      (plan.same ? ', ' + plan.same + ' είναι ήδη στο αρχείο 1' : '') + '.');
    plan.todo.slice(0, 40).forEach(function (t) { lines.push('  ' + swimMergeItemLabel_(t)); });
    if (plan.todo.length > 40) lines.push('  … και ' + (plan.todo.length - 40) + ' ακόμη.');
    plan.skipped.forEach(function (s) { lines.push('  Δεν διαβάζεται (θα μείνει στο άλλο αρχείο): ' + swimMergeItemLabel_(s)); });
    var auxText = swimMergeAuxText_(plan.aux);
    if (auxText) lines.push(auxText);
    lines.push('');
    lines.push('Για τη συγχώνευση: τρέξε τη swimReportsFilesMerge. Κάθε ανάλυση ξαναφτιάχνεται στο αρχείο 1 (λίγα δευτερόλεπτα η καθεμία)· ' +
      'αν είναι πολλές, θα σου πει να την ξανατρέξεις.');
  }
  if (plan.log.length) {
    lines.push('');
    lines.push('Αλλαγές του αρχείου: ' + plan.log.map(function (x) { return x.at + ' ' + (x.from || '–') + ' → ' + x.to + ' (' + x.why + ')'; }).join(' · '));
  }
  return lines.join('\n');
}

/** «1 ανάλυση», «3 αναλύσεις». */
function swimCount_(n, one, many) {
  return n + ' ' + (n === 1 ? one : many);
}

/**
 * Ένα μήνυμα στο αρχείο καταγραφής και, όταν το φύλλο είναι ανοιχτό, σε παράθυρο που δεν περιμένει OK (2.16.3: ένα alert κρατούσε την
 * εκτέλεση ανοιχτή ως το όριο των 6 λεπτών, αφού είχε τελειώσει η δουλειά).
 */
function swimSay_(title, text) {
  Logger.log(title + '\n' + text);
  try {
    var html = HtmlService.createHtmlOutput('<pre style="white-space:pre-wrap;font:13px/1.45 Arial,sans-serif;margin:0">' +
      swimHtmlText_(text) + '</pre>').setWidth(700).setHeight(480);
    SpreadsheetApp.getUi().showModelessDialog(html, title);
  } catch (e2) { /* χωρίς ανοιχτό φύλλο: το κείμενο είναι στο αρχείο καταγραφής */ }
}

function swimHtmlText_(text) {
  return String(text === null || text === undefined ? '' : text).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
}

// ---------------------------------------------------------------------------------------------
// Μενού & ρύθμιση
// ---------------------------------------------------------------------------------------------

function swimOnOpen(e) {
  SpreadsheetApp.getUi().createMenu('Swim Analysis')
    .addItem('1. Αρχική ρύθμιση', 'swimSetup')
    .addItem('2. Στοιχεία σύνδεσης για το Kinovea', 'swimShowConnectionInfo')
    .addSeparator()
    .addItem('Άνοιγμα των αναφορών (reports)', 'swimOpenReports')
    .addItem('PDF της επιλεγμένης ανάλυσης', 'swimPdfSelected')
    .addItem('Επαναδημιουργία της επιλεγμένης ανάλυσης', 'swimRebuildSelected')
    .addItem('Σελίδες PDF: νέα μέτρηση', 'swimPdfPagesCheck')
    .addItem('Έλεγχος γραφημάτων στο PDF', 'swimChartsCheck')
    .addItem('Report για τις επιλεγμένες αναλύσεις', 'swimReportsSelected')
    .addItem('PDF για τις επιλεγμένες αναλύσεις', 'swimPdfsSelected')
    .addSeparator()
    .addSubMenu(SpreadsheetApp.getUi().createMenu('Βιβλιοθήκη παλιών αναλύσεων')
      .addItem('Οδηγίες', 'swimOpenLibrary')
      .addItem('1. Φόρτωση για έλεγχο', 'swimLibraryLoad')
      .addItem('2. Καταχώριση των επιλεγμένων', 'swimLibraryImport'))
    .addSeparator()
    .addItem('Elite αναφορές (άνοιγμα)', 'swimOpenReferences')
    .addItem('Η επιλεγμένη ανάλυση ως elite αναφορά', 'swimReferenceSelected')
    .addItem('Επίπεδα 2015–2024 (άνοιγμα)', 'swimOpenBenchmarks')
    .addItem('Ζώνες ΔΑΚ (υπολογισμός από όλες τις αναλύσεις)', 'swimOpenDakZones')
    .addItem('Elite καρέ (άνοιγμα)', 'swimOpenEliteFrames')
    .addSeparator()
    .addItem('Δοκιμαστικός αγώνας (demo)', 'swimCreateDemo')
    .addSeparator()
    .addItem('Νέο token (ακυρώνει το παλιό)', 'swimResetToken')
    .addToUi();
}

function swimSetup() {
  var props = swimProps_();
  var ss = SpreadsheetApp.getActiveSpreadsheet();
  if (ss) props.setProperty('SWIM_DATA_SPREADSHEET_ID', ss.getId());
  if (!props.getProperty('SWIM_TOKEN')) props.setProperty('SWIM_TOKEN', Utilities.getUuid().replace(/-/g, ''));

  var data = swimDataSpreadsheet_();
  var reports = swimReportsSpreadsheet_();
  swimIndexSheet_(reports);
  swimReferencesSheet_(reports);
  swimBenchmarksSheet_(reports);
  swimEliteSheet_(reports);
  swimSummarySheet_(data);
  swimReportFolder_();
  try { swimSubFolder_(SWIM_SNAPSHOT_FOLDER); swimSubFolder_(SWIM_ELITE_FOLDER); } catch (e) { /* δημιουργούνται με την πρώτη εικόνα */ }
  swimEnsureMenuTrigger_(data);

  var athletes = swimAthletes_();
  Logger.log('Token: ' + swimGetToken_());
  Logger.log('Αναφορές: ' + reports.getUrl());
  Logger.log('Αθλητές: ' + athletes.athletes.length + ' από το φύλλο "' + athletes.sheet + '"');
  var st = swimProjectStatus_();
  Logger.log(st.doPostOk ? 'doPost: OK' : (st.doPost ? 'doPost: υπάρχει – πρόσθεσε στην αρχή του: var swimResponse = swimTryHandlePost(e); if (swimResponse) return swimResponse;'
    : 'doPost: λείπει – πρόσθεσε: function doPost(e) { return swimDoPost(e); }'));
  try { swimShowConnectionInfo(); } catch (e) { /* εκτέλεση χωρίς ανοιχτό φύλλο: τα στοιχεία είναι στο αρχείο καταγραφής */ }
}

/** Αν το onOpen του project δεν καλεί το swimOnOpen, εγκαθιστά trigger ώστε να εμφανίζεται το μενού. */
function swimEnsureMenuTrigger_(ss) {
  var simpleCallsUs = false;
  try {
    simpleCallsUs = (typeof onOpen === 'function') && String(onOpen).indexOf('swimOnOpen') >= 0;
  } catch (e) {
    simpleCallsUs = false;
  }
  var triggers = ScriptApp.getProjectTriggers().filter(function (t) { return t.getHandlerFunction() === 'swimOnOpen'; });
  if (simpleCallsUs) {
    triggers.forEach(function (t) { ScriptApp.deleteTrigger(t); });
  } else if (!triggers.length && ss) {
    ScriptApp.newTrigger('swimOnOpen').forSpreadsheet(ss).onOpen().create();
  }
}

/** Ελέγχει αν το project έχει doPost που περνά τα αιτήματα του Kinovea στο swimDoPost / swimTryHandlePost. */
function swimProjectStatus_() {
  var st = { doPost: false, doPostOk: false };
  try {
    st.doPost = typeof doPost === 'function';
    var src = st.doPost ? String(doPost) : '';
    st.doPostOk = src.indexOf('swimDoPost') >= 0 || src.indexOf('swimTryHandlePost') >= 0;
  } catch (e) { st.doPost = false; }
  return st;
}

function swimProjectStatusHtml_() {
  var st = swimProjectStatus_();
  if (st.doPostOk) return '<p style="color:#2e8b57">✔ Το doPost του project περνά τα αιτήματα του Kinovea.</p>';
  if (!st.doPost)
    return '<p style="color:#c06e00">⚠ Το project δεν έχει doPost, οπότε το Kinovea δεν μπορεί να στείλει δεδομένα. ' +
      'Φτιάξε νέο αρχείο (+ → Σενάριο, π.χ. SwimDoPost) μόνο με τη γραμμή:<br>' +
      '<code>function doPost(e) { return swimDoPost(e); }</code><br>και κάνε νέα έκδοση της ανάπτυξης.</p>';
  return '<p style="color:#c06e00">⚠ Το project έχει ήδη δικό του doPost. Βάλε στην πρώτη γραμμή του:<br>' +
    '<code>var swimResponse = swimTryHandlePost(e); if (swimResponse) return swimResponse;</code></p>';
}

function swimResetToken() {
  swimProps_().setProperty('SWIM_TOKEN', Utilities.getUuid().replace(/-/g, ''));
  swimShowConnectionInfo();
}

function swimShowConnectionInfo() {
  var token = swimGetToken_() || '(τρέξε πρώτα: Swim Analysis → 1. Αρχική ρύθμιση)';
  var reportsUrl = '';
  try { reportsUrl = swimReportsSpreadsheet_().getUrl(); } catch (e) { reportsUrl = ''; }
  var athletes = 0, athleteSheet = '';
  try { var a = swimAthletes_(); athletes = a.athletes.length; athleteSheet = a.sheet; } catch (e) { athletes = 0; }
  var html =
    '<div style="font-family:Arial;font-size:13px;line-height:1.5">' +
    '<p><b>Token</b> (επικόλλησέ το στην καρτέλα Σύνδεση του πάνελ στο Kinovea):</p>' +
    '<input style="width:100%;font-size:13px" readonly value="' + token + '" onclick="this.select()">' +
    '<p style="margin-top:14px"><b>Διεύθυνση Web App</b>: αντέγραψε τη διεύθυνση που τελειώνει σε <code>/exec</code> ' +
    'από το Apps Script → Ανάπτυξη → Διαχείριση αναπτύξεων → ενεργή ανάπτυξη → Web app → URL. ' +
    'Μετά από κάθε αλλαγή κώδικα: ✏️ → Έκδοση: Νέα έκδοση → Deploy (η διεύθυνση μένει ίδια).</p>' +
    '<p>Αθλητές για το Kinovea: <b>' + athletes + '</b>' + (athleteSheet ? ' (φύλλο "' + athleteSheet + '")' : ' – δεν βρέθηκε φύλλο με στήλες unique_id και ΟΝΟΜΑΤΕΠΩΝΥΜΟ') + '</p>' +
    (reportsUrl ? '<p>Αναφορές: <a href="' + reportsUrl + '" target="_blank">' + SWIM_REPORTS_TITLE + '</a></p>' : '') +
    swimProjectStatusHtml_() +
    '<p style="color:#666">Έκδοση backend ' + SWIM_VERSION + '</p></div>';
  SpreadsheetApp.getUi().showModalDialog(HtmlService.createHtmlOutput(html).setWidth(560).setHeight(460), 'Σύνδεση με Kinovea');
}

function swimOpenReports() {
  var url = swimReportsSpreadsheet_().getUrl();
  var html = '<div style="font-family:Arial;font-size:13px"><p><a href="' + url + '" target="_blank">Άνοιγμα: ' + SWIM_REPORTS_TITLE + '</a></p>' +
    '<p style="color:#666">Ένα φύλλο ανά ανάλυση. Η λίστα όλων των αναλύσεων είναι και στο φύλλο "' + SWIM_SUMMARY_SHEET + '" εδώ.</p></div>';
  SpreadsheetApp.getUi().showModalDialog(HtmlService.createHtmlOutput(html).setWidth(420).setHeight(140), 'Αναφορές');
}

/** Race ID της ανάλυσης που είναι επιλεγμένη: γραμμή στο "Αναλύσεις Αγώνων" ή ενεργό φύλλο αγώνα. */
function swimSelectedRaceId_() {
  var ss = SpreadsheetApp.getActiveSpreadsheet();
  var sheet = ss.getActiveSheet();
  if (sheet.getName() === SWIM_SUMMARY_SHEET) {
    var row = sheet.getActiveRange().getRow();
    if (row < 2) return null;
    // (2.28.0) Η γραμμή ενός κολυμβητή ομαδικού («<αγώνας>#<σκέλος>»): ο αγώνας της ομάδας.
    var id = String(sheet.getRange(row, SWIM_SUM.raceId + 1).getValue() || '').replace(/#[1-4]$/, '');
    return id || null;
  }
  var race = swimRaceFromSheet_(sheet);
  return race ? race.id : null;
}

function swimStoredRace_(raceId) {
  var index = swimIndexSheet_(swimReportsSpreadsheet_());
  var row = swimIndexRow_(index, raceId);
  if (!row) return null;
  var data = index.getRange(row, 1, 1, SWIM_INDEX_HEADERS.length).getValues()[0];
  try { return { row: row, race: JSON.parse(swimIndexText_(data[SWIM_IDX.json])), sheetId: String(data[SWIM_IDX.sheetId]) }; } catch (e) { return null; }
}

function swimRaceFromSheet_(sheet) {
  var ss = sheet.getParent();
  var index = ss.getSheetByName(SWIM_INDEX_SHEET);
  if (!index) return null;
  var last = index.getLastRow();
  if (last < 2) return null;
  var data = index.getRange(2, 1, last - 1, SWIM_INDEX_HEADERS.length).getValues();
  for (var i = 0; i < data.length; i++) {
    if (String(data[i][SWIM_IDX.sheetId]) === String(sheet.getSheetId())) {
      try { return JSON.parse(swimIndexText_(data[i][SWIM_IDX.json])); } catch (e) { return null; }
    }
  }
  return null;
}

function swimRebuildSelected() {
  var ui = SpreadsheetApp.getUi();
  var id = swimSelectedRaceId_();
  var stored = id ? swimStoredRace_(id) : null;
  if (!stored) { ui.alert('Επίλεξε μια γραμμή στο φύλλο "' + SWIM_SUMMARY_SHEET + '" και ξαναδοκίμασε.'); return; }
  var index = swimIndexSheet_(swimReportsSpreadsheet_());
  index.getRange(stored.row, SWIM_IDX.layout + 1).setValue('');
  swimWithLang_(stored.race.lang, function () { return swimUpsertRace_(stored.race); });
  ui.alert('Η ανάλυση δημιουργήθηκε ξανά.');
}

function swimPdfSelected() {
  var ui = SpreadsheetApp.getUi();
  var id = swimSelectedRaceId_();
  var stored = id ? swimStoredRace_(id) : null;
  if (!stored) { ui.alert('Επίλεξε μια γραμμή στο φύλλο "' + SWIM_SUMMARY_SHEET + '" και ξαναδοκίμασε.'); return; }
  var reports = swimReportsSpreadsheet_();
  // Πρώτα το φύλλο, με τις αλλαγές σελίδας του PDF (και για αγώνα χωρίς report, π.χ. από τη βιβλιοθήκη), στη γλώσσα του αγώνα.
  var made = swimWithLang_(stored.race.lang, function () { return swimUpsertRace_(stored.race); });
  var pdfs = swimExportPdfs_(reports, made);
  var info = pdfs.pdf;
  swimSetSummaryPdf_(id, info.url);
  var archived = swimArchiveRaceReport_(stored.race, info, info.blob);
  var link = function (f) { return '<p><a href="' + f.url + '" target="_blank">Άνοιγμα ' + f.name + '</a></p>'; };
  var html = '<div style="font-family:Arial;font-size:13px"><p>Το PDF αποθηκεύτηκε στον φάκελο <b>' + SWIM_REPORT_FOLDER + '</b>.</p>' +
    '<p>' + (archived.ok ? 'Μπήκε και στο «' + SWIM_FILES_SHEET + '» του KOE App.' : String(archived.message || '')) + '</p>' +
    link(info) + (pdfs.short ? link(pdfs.short) : '') + '</div>';
  ui.showModalDialog(HtmlService.createHtmlOutput(html).setWidth(420).setHeight(pdfs.short ? 200 : 170), 'Report PDF');
}

/** Δοκιμαστικός αγώνας 100μ. ελεύθερο (με τεχνική ανάλυση εκκίνησης και στροφής), για να δεις το report χωρίς Kinovea. */
function swimDemoRace_() {
  var cps = [15, 25, 35, 45, 50, 65, 75, 85, 95, 100];
  var times = [6.10, 10.95, 16.02, 21.12, 23.80, 30.15, 35.55, 41.02, 46.55, 49.42];
  var strokes = [];
  var t;
  for (t = 4.95; t < 23.6; t += 0.615) strokes.push(Math.round(t * 100) / 100);
  for (t = 28.70; t < 49.2; t += 0.64) strokes.push(Math.round(t * 100) / 100);
  return {
    id: 'demo-100fs', athlete: 'Αθλητής Δοκιμής', athleteId: '', club: 'Δοκιμαστικό σωματείο', category: '', style: 'fs', relay: false,
    distance: 100, distanceLabel: '100', pool: 50, poolUnit: 'm',
    competition: 'Δοκιμή συστήματος', location: 'Αθήνα', round: 'Final', date: Utilities.formatDate(new Date(), Session.getScriptTimeZone(), 'd.M.yyyy'),
    checkpoints: cps.map(function (d, i) { return { d: d, t: times[i] }; }),
    strokes: strokes,
    kicks: [1.5, 1.9, 2.3, 2.7, 3.1, 3.5, 3.9, 25.0, 25.4, 25.8, 26.2, 26.6, 27.0],
    breakouts: [4.62, 28.35],
    feetOff: [0.68, 24.40],
    entries: [0.98],
    manual: { reaction: 0.62, entryDistHands: 3.4, entryDistHips: 3.1, underwaterDist: 11.8, breakoutDist: 12.1,
      turns: { '50': { underwaterDist: 9.1 } }, finishLastStrokeDist: 0.35 },
    tech: {
      phases: [
        { id: 'start', kind: 'start', values: { reaction: 0.21, handsOff: 0.39, backFoot: 0.55, blockTime: 0.68, blockPhase: 0.47, flight: 0.30,
          entryTime: 0.98, entryDist: 3.4, t5: 1.62, t10: 3.71, t15: 6.10, v0_5: 3.09, v5_10: 2.39, v10_15: 2.10, underwater: 3.64, kicks: 7,
          kickRate: 2.5, kickDist: 1.6, breakoutTime: 4.62, breakoutDist: 12.1, uwVel: 2.45, firstStroke: 4.95 } },
        { id: 'turn50', kind: 'turn', wall: 50, values: { in5: 2.68, lastStrokeGap: 0.55, lastStrokeDist: 1.1, rotation: 0.42, contact: 0.27,
          turnTime: 0.82, out5: 1.35, out10: 3.55, out15: 6.35, inOut5: 4.03, inOut10: 6.23, inOut15: 9.03, underwater: 3.95, kicks: 6,
          kickRate: 2.4, kickDist: 1.5, breakoutTime: 28.35, breakoutDist: 9.1, uwVel: 2.30, firstStroke: 28.70 } }
      ],
      angles: [
        { id: 'a1', name: 'Γωνία γονάτου (ετοιμότητα)', t: 0.05, deg: 128, phase: 'start' },
        { id: 'a2', name: 'Γωνία εισόδου', t: 0.98, deg: 38, phase: 'start' },
        { id: 'a3', name: 'Γωνία γονάτου (επαφή)', t: 24.2, deg: 92, phase: 'turn50' }
      ],
      snapshots: []
    }
  };
}

function swimCreateDemo() {
  var res = swimUpsertRace_(swimDemoRace_());
  var html = '<div style="font-family:Arial;font-size:13px"><p>Δημιουργήθηκε ο δοκιμαστικός αγώνας.</p>' +
    '<p><a href="' + res.sheetUrl + '" target="_blank">Άνοιγμα του report</a></p>' +
    '<p style="color:#666">Μπήκε και μία γραμμή στο φύλλο "' + SWIM_SUMMARY_SHEET + '" (μπορείς να τη διαγράψεις).</p></div>';
  SpreadsheetApp.getUi().showModalDialog(HtmlService.createHtmlOutput(html).setWidth(420).setHeight(170), 'Demo');
}

// ---------------------------------------------------------------------------------------------
// Τα αγγλικά του report (2.7.7): ελληνικό κείμενο → αγγλικά, για τα swimT_, swimTF_ (με τα ίδια κενά {0}, {1}…) και
// swimL_. Οι όροι όπως στο Kinovea (SwimLangEnglish): ΔΑΚ → SPI, Συχνότητα → Stroke rate, Έξοδος → Breakout, μ. → m.
// ---------------------------------------------------------------------------------------------

var SWIM_EN_ = {
  // (2.28.0) Τα ομαδικά: το PDF στην καρτέλα κάθε κολυμβητή.
  'Κανένας κολυμβητής της σκυταλοδρομίας δεν είναι από το KOE App: το PDF δεν μπήκε στο «Αρχεία Αθλητών/τριων».':
    'No swimmer of the relay is from the KOE App: the PDF did not go into "Αρχεία Αθλητών/τριων".',
  'στην καρτέλα {0} από τους {1} κολυμβητές': 'on the card of {0} of the {1} swimmers',
  // Μηνύματα προς το Kinovea (σφάλματα και προειδοποιήσεις)
  'Λάθος token. Αντέγραψε ξανά το token από το μενού Swim Analysis → Στοιχεία σύνδεσης.':
    'Wrong token. Copy the token again from the menu Swim Analysis → "Στοιχεία σύνδεσης".',
  'Το φύλλο είναι απασχολημένο, θα ξαναπροσπαθήσει.': 'The sheet is busy, it will try again.',
  'Δεν βρέθηκε το Google Sheet. Τρέξε πρώτα τη συνάρτηση swimSetup από το Apps Script.':
    'The Google Sheet was not found. First run the function swimSetup from the Apps Script.',
  'Το Google Sheet (KOE App) δεν άνοιξε αυτή τη στιγμή (το Google δεν απάντησε)· το Kinovea θα ξαναδοκιμάσει μόνο του.':
    'The Google Sheet (KOE App) did not open right now (Google did not answer); Kinovea will try again by itself.',
  'Το Google Sheet των αναλύσεων δεν άνοιξε αυτή τη στιγμή (το Google δεν απάντησε)· το Kinovea θα ξαναδοκιμάσει μόνο του.':
    'The Google Sheet of the analyses did not open right now (Google did not answer); Kinovea will try again by itself.',
  'Το Google Sheet των αναλύσεων είναι στον κάδο του Drive: επανέφερέ το (Drive → Κάδος → Επαναφορά) και το Kinovea θα ξαναδοκιμάσει μόνο του.':
    'The Google Sheet of the analyses is in the Drive trash: restore it (Drive → Trash → Restore) and Kinovea will try again by itself.',
  'Χρειάζονται το ονοματεπώνυμο και η χώρα (κωδικός τριών γραμμάτων, π.χ. ITA).':
    'The full name and the country are needed (three-letter code, e.g. ITA).',
  'Οι αθλητές της Ελλάδας είναι στο μητρώο της ΚΟΕ, με τον αριθμό μητρώου τους.':
    'The swimmers of Greece are in the KOE registry, with their registration number.',
  'Το PDF δεν βρέθηκε.': 'The PDF was not found.',
  'Ο αθλητής δεν είναι στο μητρώο της ΚΟΕ (αριθμός μητρώου): το PDF δεν μπήκε στο «Αρχεία Αθλητών/τριων».':
    'The athlete is not in the KOE registry (registration number): the PDF was not added to "Αρχεία Αθλητών/τριων".',
  'Δεν βρέθηκε το φύλλο «Αρχεία Αθλητών/τριων» στο KOE App.': 'The sheet "Αρχεία Αθλητών/τριων" was not found in the KOE App.',
  'Το φύλλο «Αρχεία Αθλητών/τριων» δεν έχει τις στήλες unique_id, profile_id και αρχείο.':
    'The sheet "Αρχεία Αθλητών/τριων" does not have the columns unique_id, profile_id and file.',
  // 2.18.1: what Google Drive refused in the folder of the files of the KOE App.
  'ο φάκελος που ήταν γνωστός': 'the folder known before',
  'αναζήτηση αρχείου της εφαρμογής': 'search for a file of the app',
  'φάκελος ενός αρχείου της εφαρμογής': 'folder of a file of the app',
  'αναζήτηση του φακέλου': 'search for the folder',
  'εγγραφή στον φάκελο': 'writing in the folder',
  'Το Google Drive:': 'Google Drive:',
  'Μπήκε με τον σύνδεσμο του PDF στο Drive: ο φάκελος των αρχείων του KOE App δεν το δέχτηκε.':
    'Added with the link of the PDF in Drive: the folder of the files of the KOE App did not take it.',
  'ο φάκελος ανήκει στο {0}': 'the folder belongs to {0}',
  'ο λογαριασμός του script {0} έχει: {1}': 'the account of the script {0} has: {1}',
  'ο λογαριασμός του script: {0}': 'the account of the script: {0}',
  'Δεν βρέθηκε ελεύθερος κωδικός για τη γραμμή του αρχείου.': 'No free code was found for the row of the file.',
  'Δεν βρέθηκε ο φάκελος των αρχείων του KOE App.': 'The folder of the files of the KOE App was not found.',
  'Μοιάζει με αθλητή που υπάρχει ήδη στους διεθνείς.': 'Looks like a swimmer who is already among the international swimmers.',
  'Χρειάζονται ο κωδικός του αθλητή και το όνομα.': 'The code of the swimmer and the name are needed.',
  'Λείπουν τα δεδομένα του αγώνα.': 'The data of the race are missing.',
  'Λείπει το id του αγώνα.': 'The id of the race is missing.',
  'Δεν υπάρχουν σημεία ελέγχου (αποστάσεις).': 'There are no checkpoints (distances).',
  'Ο χρόνος στα {0} δεν είναι μεγαλύτερος από τον προηγούμενο.': 'The time at {0} is not greater than the previous one.',
  'γραμμή {0}: άγνωστο στυλ "{1}"': 'row {0}: unknown stroke "{1}"',
  'γραμμή {0}: λείπει η απόσταση': 'row {0}: the distance is missing',
  'γραμμή {0}: μη έγκυρος χρόνος "{1}"': 'row {0}: invalid time "{1}"',
  'Η αναφορά χρειάζεται στυλ και απόσταση.': 'The reference needs a stroke and a distance.',
  'Η αναφορά δεν έχει χρόνους.': 'The reference has no times.',
  'Δεν βρέθηκε το φύλλο για PDF.': 'The sheet for the PDF was not found.',
  'Αποτυχία εξαγωγής PDF (HTTP {0}).': 'The PDF export failed (HTTP {0}).',
  'Λείπει η εικόνα.': 'The image is missing.',
  'Η εικόνα είναι μεγαλύτερη από 2 MB.': 'The image is larger than 2 MB.',
  'Λείπει το id του αγώνα ή του στιγμιότυπου.': 'The id of the race or of the snapshot is missing.',
  'Λείπει το id του αγώνα ή οι εικόνες.': 'The id of the race or the images are missing.',
  'Έως 30 εικόνες σε κάθε αποστολή.': 'Up to 30 images in each upload.',
  'μη έγκυρο id εικόνας': 'invalid image id',
  'Το elite καρέ χρειάζεται τίτλο.': 'The elite frame needs a title.',
  'Λείπει το id της εικόνας.': 'The id of the image is missing.',
  'Η εικόνα δεν είναι στα στιγμιότυπα ή στη βιβλιοθήκη elite καρέ.': 'The image is not among the snapshots or in the elite frame library.',
  'Η εικόνα είναι πολύ μεγάλη για προεπισκόπηση (πάνω από 4 MB).': 'The image is too large for a preview (over 4 MB).',
  // Επικεφαλίδα και πλακίδια
  'Κ.Ο.Ε. · Ανάλυση αγώνα με Kinovea': 'KOE · Race analysis with Kinovea',
  'Κ.Ο.Ε. · Τεχνική ανάλυση με Kinovea': 'KOE · Technical analysis with Kinovea',
  'TECHNICAL ANALYSIS · ΕΚΚΙΝΗΣΕΙΣ & ΣΤΡΟΦΕΣ': 'TECHNICAL ANALYSIS · STARTS & TURNS',
  'Ενημέρωση {0} · έκδοση {1}': 'Updated {0} · version {1}',
  'Τεχνική ανάλυση (προπόνηση)': 'Technical analysis (training)',
  'Πισίνα ': 'Pool ',
  ' (σκυταλοδρομία)': ' (relay)',
  ' (σκέλος σκυταλοδρομίας)': ' (relay leg)',
  'Ακύρωση (DQ)': 'Disqualified (DQ)',
  '  (Διάδρομος {0})': '  (Lane {0})',
  'Μητρώο ': 'Reg. no. ',
  'ΔΑΚ': 'SPI',
  'ΔΑΚ (μ.ο.)': 'SPI (mean)',
  'ΔΑΚ 50άρι': 'SPI of the 50',
  'Δείκτης Απόδοσης Κολύμβησης (μ.ο. 50άρι)': 'Swimming Performance Index (average of the 50s)',
  'ΤΕΛΙΚΟΣ ΧΡΟΝΟΣ': 'FINAL TIME',
  'λεπτά:δευτερόλεπτα': 'minutes:seconds',
  'ΜΕΣΗ ΤΑΧΥΤΗΤΑ': 'AVERAGE SPEED',
  'ΣΥΧΝΟΤΗΤΑ': 'STROKE RATE',
  'κύκλοι/λεπτό · ολόκληρα 50άρια': 'cycles/min · whole 50s',
  'κύκλοι/λεπτό · καθαρή κολύμβηση': 'cycles/min · clean swimming',
  'ΜΗΚΟΣ ΧΕΡΙΑΣ': 'DISTANCE PER STROKE',
  'm/χεριά (yd: ÷0.9144)': 'm/stroke (yd: ÷0.9144)',
  'm/χεριά · ολόκληρα 50άρια': 'm/stroke · whole 50s',
  'm/χεριά · καθαρή κολύμβηση': 'm/stroke · clean swimming',
  'ΕΚΚΙΝΗΣΗ 0-15': 'START 0-15',
  'δευτερόλεπτα από το σήμα': 'seconds from the signal',
  'ΣΤΡΟΦΕΣ': 'TURNS',
  '% του χρόνου (-5/+15)': '% of the time (-5/+15)',
  'ΠΡΟΣΠΑΘΕΙΕΣ': 'ATTEMPTS',
  '{0} εκκινήσεις · {1} στροφές': '{0} starts · {1} turns',
  'ΚΑΛΥΤΕΡΟ 0-15': 'BEST 0-15',
  'εκκίνηση (s)': 'start (s)',
  'ΚΑΛΥΤΕΡΟ ΤΟΙΧΟΣ→15': 'BEST WALL→15',
  'στροφή (s)': 'turn (s)',
  'ΧΡΟΝΟΣ ΣΤΡΟΦΗΣ': 'TURN TIME',
  'καλύτερος (s)': 'best (s)',
  'ΔΕΛΦΙΝΙΣΜΟΙ': 'DOLPHIN KICKS',
  'μέσος όρος': 'average',
  'ΣΥΧΝ. ΔΕΛΦΙΝΙΣΜΩΝ': 'KICK RATE',
  'δελφ./s (μ.ο.)': 'kicks/s (avg.)',
  'ΕΞΟΔΟΣ': 'BREAKOUT',
  '{0} από τον τοίχο (μ.ο.)': '{0} from the wall (avg.)',
  // Μονάδες και στυλ
  'μ.': 'm',
  'Ελεύθερο': 'Freestyle',
  'Ύπτιο': 'Backstroke',
  'Πρόσθιο': 'Breaststroke',
  'Πεταλούδα': 'Butterfly',
  'Μικτή': 'IM',
  // Εκκίνηση, χρόνοι και χεριές, ανά 50
  'Εκκίνηση (χρόνοι από το σήμα εκκίνησης)': 'Start (times from the start signal)',
  'Χρόνος Αντίδρασης – πρώτη κίνηση (sec)': 'Reaction time – first movement (sec)',
  'Χρόνος Πάνω στον βατήρα (sec)': 'Time on the block (sec)',
  'Χρόνος έως την είσοδο (sec)': 'Time to the entry (sec)',
  'Χρόνος έως την είσοδο του κεφαλιού (sec)': 'Time to the head entry (sec)',
  'Απόσταση εισόδου (κεφάλι) ({0})': 'Entry distance (head) ({0})',
  'Ταχύτητα εισόδου (κεφάλι) (m/s)': 'Entry speed (head) (m/s)',
  'Απόσταση εισόδου (Χέρια) ({0})': 'Entry distance (hands) ({0})',
  'Απόσταση εισόδου (Ισχία) ({0})': 'Entry distance (hips) ({0})',
  'Ταχύτητα εισόδου (Χέρια) (m/s)': 'Entry speed (hands) (m/s)',
  'Ταχύτητα εισόδου (Ισχία) (m/s)': 'Entry speed (hips) (m/s)',
  'Ταχύτητα εισόδου (Πόδια) (m/s)': 'Entry speed (feet) (m/s)',
  'Χρόνος έως την έξοδο από το νερό (sec)': 'Time to the breakout (sec)',
  'Υποβρύχιοι Δελφινισμοί': 'Underwater dolphin kicks',
  'Απόσταση κάτω από το νερό ({0})': 'Underwater distance ({0})',
  'Απόσταση Εξόδου από το νερό (κεφάλι) ({0})': 'Breakout distance (head) ({0})',
  'Μέση ταχύτητα από το σήμα έως την έξοδο (m/s)': 'Average speed from the signal to the breakout (m/s)',
  'Πτήση: βατήρας → είσοδος (sec)': 'Flight: block → entry (sec)',
  'Χρόνος 15{0} (sec)': '15{0} time (sec)',
  'Χρόνοι & Χεριές (Timing Data)': 'Times & Strokes (Timing Data)',
  'Χεριές τμήματος': 'Segment strokes',
  'Χρόνος τμήματος (s)': 'Segment time (s)',
  'Μέση ταχύτητα από εκκίνηση (m/s)': 'Average speed from the start (m/s)',
  'Στυλ': 'Stroke',
  'Μήκος κύκλου SL (m/κύκλο)': 'Cycle length SL (m/cycle)',
  'DPS (yd/χεριά)': 'DPS (yd/stroke)',
  'Ανά 50{0} · ΔΑΚ (Δείκτης Απόδοσης Κολύμβησης)': 'Per 50{0} · SPI (Swimming Performance Index)',
  'Χρόνος {0} (s)': '{0} time (s)',
  'Χρόνος (σωρευτικός)': 'Time (cumulative)',
  'Χεριές {0}': '{0} strokes',
  'StrRate καθαρής κολύμβησης (Cycles/min)': 'StrRate of clean swimming (Cycles/min)',
  'DPS καθαρής κολύμβησης (m/stroke)': 'DPS of clean swimming (m/stroke)',
  'Μέση ταχύτητα (m/s)': 'Average speed (m/s)',
  'Διαφορά από προηγ. 50 (s)': 'Difference from prev. 50 (s)',
  'Χρόνος 100{0} (s)': '100{0} time (s)',
  'SL καθαρής κολύμβησης (m/κύκλο)': 'SL of clean swimming (m/cycle)',
  'ΔΑΚ ανά 10yd': 'SPI per 10yd',
  'Μέση ταχύτητα (yd/s)': 'Average speed (yd/s)',
  'Σύνολο': 'Total',
  // Στροφές, τερματισμός, καθαρή κολύμβηση, σύνθεση
  'Στροφές': 'Turns',
  'Τοίχος ({0})': 'Wall ({0})',
  'Χρόνος προσέγγισης 5{0} (s)': '5{0} approach time (s)',
  'Χρόνος -5/+15{0} (s)': '-5/+15{0} time (s)',
  'Χρόνος στροφής (s)': 'Turn time (s)',
  'Μέτρα κάτω από το νερό ({0})': 'Underwater distance ({0})',
  'Χρόνος κάτω από το νερό (s)': 'Underwater time (s)',
  'Δελφινισμοί': 'Dolphin kicks',
  'Μέση ταχύτητα -5/+15{0} (m/s)': 'Average speed -5/+15{0} (m/s)',
  'Μέση ταχύτητα από στροφή έως έξοδο (m/s)': 'Average speed from the turn to the breakout (m/s)',
  'Υποβρύχια ταχύτητα: αποκόλληση → έξοδος (m/s)': 'Underwater speed: push-off → breakout (m/s)',
  'Ταχύτητα: σήμα → είσοδος χεριών (m/s)': 'Speed: signal → hands entry (m/s)',
  'Μέση ταχύτητα σήμα → είσοδος χεριών': 'Average speed signal → hands entry',
  'Ταχύτητα: σήμα → είσοδος κεφαλιού (m/s)': 'Speed: signal → head entry (m/s)',
  'Μέση ταχύτητα σήμα → είσοδος κεφαλιού': 'Average speed signal → head entry',
  'Ταχύτητα: είσοδος → έξοδος (m/s)': 'Speed: entry → breakout (m/s)',
  'Ταχύτητα: έξοδος → 15{0} (m/s)': 'Speed: breakout → 15{0} (m/s)',
  'Ταχύτητα: έξοδος → +15{0} (m/s)': 'Speed: breakout → +15{0} (m/s)',
  'Ποσοστό στον τελικό χρόνο': 'Share of the final time',
  'Τελευταία χεριά → τοίχος (s)': 'Last stroke → wall (s)',
  'Τοίχος → κεφάλι στα +15{0} (s)': 'Wall → head at +15{0} (s)',
  'Είδος στροφής': 'Turn type',
  'αλλαγή σκυταλοδρομίας': 'relay exchange',
  'ανάποδη': 'flip',
  'ανοιχτή': 'open',
  'Τερματισμός': 'Finish',
  'Χρόνος τελευταίων 15{0} (s)': 'Last 15{0} time (s)',
  'Χρόνος τελευταίων 5{0} (s)': 'Last 5{0} time (s)',
  'Χεριές τελευταίων 5{0}': 'Last 5{0} strokes',
  'Προσέγγιση τοίχου σε sec (τελευταία χεριά)': 'Wall approach time in sec (last stroke)',
  'Προσέγγιση τοίχου σε μήκος {0} (τελευταία χεριά)': 'Wall approach distance in {0} (last stroke)',
  'Μέση ταχύτητα τελευταίων 5{0} (m/s)': 'Average speed of the last 5{0} (m/s)',
  'Ειδικοί τομείς (καθαρή κολύμβηση)': 'Clean swimming segments',
  'Τμήμα': 'Segment',
  'Χρόνος (s)': 'Time (s)',
  'Ταχύτητα (m/s)': 'Speed (m/s)',
  'Μεταβολή ταχύτητας (m/s)': 'Speed change (m/s)',
  'Ποσοστό του συνολικού χρόνου': 'Share of the total time',
  'Χεριές': 'Strokes',
  'Σύνθεση αγώνα (ποσοστό του συνολικού χρόνου)': 'Race composition (share of the total time)',
  'Φάση': 'Phase',
  'Ποσοστό': 'Share',
  'Εκκίνηση: 0-15{0} · Στροφές: -5/+15{0} · Τερματισμός: τελευταία 5{0}': 'Start: 0-15{0} · Turns: -5/+15{0} · Finish: last 5{0}',
  'Εκκίνηση': 'Start',
  'Κολύμβηση': 'Swimming',
  'ΔΑΚ = (Χεριές + Χρόνος από τα 15{0} έως τον τοίχο) / (μέτρα / 10), για κάθε μήκος: σε πισίνα 50μ. /3,5 όπως στο Excel, σε πισίνα 25 /1,0 ανά μήκος.':
    'SPI = (Strokes + Time from 15{0} to the wall) / (meters / 10), for each length: in a 50m pool /3.5 as in the Excel, in a 25 pool /1.0 per length.',
  ' Σε γιάρδες και «ανά 10yd».': ' In yards also "per 10yd".',
  ' Το «15» είναι το σημάδι των 15μ. (16.4yd)· η StrRate από όλους τους κύκλους κάθε μήκους.': ' The "15" is the 15m mark (16.4yd); StrRate from all the cycles of each length.',
  'StrRate, DPS, SL μόνο στην καθαρή κολύμβηση (15{0} μετά τον τοίχο έως 5{0} πριν τον επόμενο). DPS: μέτρα ανά χεριά (ελ./υπτ. ανά χέρι) · SL: μέτρα ανά κύκλο = ταχύτητα × 60 ÷ StrRate.':
    'StrRate, DPS, SL only in clean swimming (15{0} after the wall to 5{0} before the next one). DPS: meters per stroke (free/back: per arm) · SL: meters per cycle = speed × 60 ÷ StrRate.',
  'Πορτοκαλί ταχύτητα: τμήμα εκκίνησης / στροφής / τελευταίων 5{0} – συμβατική (στον τοίχο μετράει η επαφή, όχι το κεφάλι). Σύγκρινε εκεί τους χρόνους.':
    'Orange speed: start / turn / last 5{0} segment – conventional (at the wall the contact counts, not the head). Compare the times there.',
  'Χρόνος στροφής: ανάποδη (ελεύθερο/ύπτιο) από την τελευταία είσοδο χεριού έως την αποκόλληση · ανοιχτή (πεταλούδα, πρόσθιο, αλλαγή στυλ) από την επαφή στον τοίχο · σκυταλοδρομία: χρόνος αλλαγής.':
    'Turn time: flip (freestyle/backstroke) from the last hand entry to the push-off · open (butterfly, breaststroke, change of stroke) from the wall contact · relay: exchange time.',
  'StrRate: από τους χρόνους των χεριών (60 ÷ χρόνος κύκλου, όπως η συχνότητα του βίντεο) όπου συμφωνούν με τις χεριές του τμήματος, αλλιώς χεριές ÷ χρόνο · Λευκά: πληκτρολόγηση · Γαλάζια: αυτόματα από το Kinovea · Γκρι: τύποι.':
    'StrRate: from the stroke times (60 ÷ cycle time, as the stroke rate of the video) where they agree with the strokes of the segment, otherwise strokes ÷ time · White: typed · Light blue: automatic from Kinovea · Grey: formulas.',
  ' Ταχύτητες σε m/s (1yd = 0,9144μ.), με τις τιμές σε yd/s στις τελευταίες στήλες.':
    ' Speeds in m/s (1yd = 0.9144m), with the values in yd/s in the last columns.',
  // Συγκριτική αναφορά (PB – αγώνας – elite)
  'Συγκριτική αναφορά: PB – αγώνας – elite': 'Comparison: PB – race – elite',
  'PB: (δεν επιλέχθηκε)': 'PB: (not selected)',
  'Elite: (δεν επιλέχθηκε)': 'Elite: (not selected)',
  'Περάσματα και ταχύτητα ανά τμήμα': 'Splits and speed per segment',
  'Απόσταση ({0})': 'Distance ({0})',
  'Χρόνος PB': 'Time PB',
  'Χρόνος': 'Time',
  'Χρόνος elite': 'Time elite',
  'Δ από PB (s)': 'Δ from PB (s)',
  'Δ από elite (s)': 'Δ from elite (s)',
  'Ταχ. PB (m/s)': 'Speed PB (m/s)',
  'Ταχ. (m/s)': 'Speed (m/s)',
  'Ταχ. elite (m/s)': 'Speed elite (m/s)',
  'Χρόνος τμήματος PB': 'Segment time PB',
  'Χρόνος τμήματος': 'Segment time',
  'Χρόνος τμήματος elite': 'Segment time elite',
  'Μεταβολή ταχ. PB': 'Speed change PB',
  'Μεταβολή ταχ.': 'Speed change',
  'Μεταβολή ταχ. elite': 'Speed change elite',
  'Συχνότητα και μήκος χεριάς (καθαρή κολύμβηση)': 'Stroke rate and distance per stroke (clean swimming)',
  'Χεριές PB': 'Strokes PB',
  'Χεριές elite': 'Strokes elite',
  'Ανά 50{0}: χρόνος, ΔΑΚ, Swolf, συχνότητα': 'Per 50{0}: time, SPI, Swolf, stroke rate',
  'ΔΑΚ PB': 'SPI PB',
  'ΔΑΚ elite': 'SPI elite',
  'Τοίχος→+15 PB': 'Wall→+15 PB',
  'Τοίχος→+15': 'Wall→+15',
  'Τοίχος→+15 elite': 'Wall→+15 elite',
  'Χρόνος στροφής PB': 'Turn time PB',
  'Χρόνος στροφής': 'Turn time',
  'Υποβρύχια PB': 'Underwater PB',
  'Υποβρύχια': 'Underwater',
  'Δελφινισμοί PB': 'Dolphin kicks PB',
  'Εκκίνηση, φάσεις και τελικός χρόνος': 'Start, phases and final time',
  'Αντίδραση (s)': 'Reaction (s)',
  'Βατήρας (s)': 'Block (s)',
  'Είσοδος (s)': 'Entry (s)',
  'Είσοδος κεφαλιού (s)': 'Head entry (s)',
  'Πτήση (s)': 'Flight (s)',
  'Έξοδος (s)': 'Breakout (s)',
  'Εκκίνηση 0-15{0} (s)': 'Start 0-15{0} (s)',
  'Στροφές -5/+15 (s)': 'Turns -5/+15 (s)',
  'Τελευταία 5{0} (s)': 'Last 5{0} (s)',
  'Κολύμβηση (s)': 'Swimming (s)',
  'Τελικός χρόνος (s)': 'Final time (s)',
  'Αγώνας': 'Race',
  // Επίπεδα 2015–2024
  'Επίπεδα (Δεδομένα 2015–2024)': 'Levels (Data 2015–2024)',
  'Δείκτης': 'Indicator',
  'Αθλητής': 'Swimmer',
  'Επίπεδο αθλητή': 'Swimmer\'s level',
  'κάτω από {0}': 'below {0}',
  'Καλύτερη Επίδοση': 'Best performance',
  'Ολυμπ./Παγκόσμιο 1ος': 'Olympic/World 1st',
  'Junior μετάλλιο': 'Junior medal',
  'Εκκίνηση 0-15{0}': 'Start 0-15{0}',
  'Στροφή → +15{0} (μ.ό.)': 'Turn → +15{0} (avg.)',
  'Στροφή → +15{0} (καλύτερη)': 'Turn → +15{0} (best)',
  'Στροφή {0}: {1} → {2}': 'Turn {0}: {1} → {2}',
  'Για τα γραφήματα': 'For the charts',
  'Επίπεδο': 'Level',
  'Εκκίνηση: επίπεδα': 'Start: levels',
  'Εκκίνηση: αθλητής': 'Start: swimmer',
  'Στροφή: επίπεδα': 'Turn: levels',
  'Στροφή: αθλητής': 'Turn: swimmer',
  // Μικτή, σκυταλοδρομίες, τελικός, γραφικά του βίντεο
  'Διαδρομές της σκυταλοδρομίας': 'Legs of the relay',
  'Συμμετοχή των στυλ στον συνολικό χρόνο': 'Share of each stroke in the total time',
  'Διαδρομή': 'Leg',
  '{0}η διαδρομή': 'Leg {0}',
  '{0}η: {1}': 'Leg {0}: {1}',
  'Κατανομή ανά 50{0}: αθλητής – {1} ({2} φιναλίστ)': 'Pacing per 50{0}: swimmer – {1} ({2} finalists)',
  'Κατανομή ανά 50{0}: αθλητής – τελικός ({1} αναφορές της ίδιας πηγής)': 'Pacing per 50{0}: swimmer – final ({1} references of the same source)',
  'Μέσος όρος τελικού': 'Average of the final',
  'Καλύτερος': 'Best',
  'Δ από μ.ο. (s)': 'Δ from the average (s)',
  'Ο αγώνας ανάμεσα στους φιναλίστ: ': 'The race among the finalists: ',
  'Τιμή': 'Value',
  'Θέση': 'Place',
  'Νικητής': 'Winner',
  'Μέσος όρος': 'Average',
  'Από τον νικητή': 'From the winner',
  'Ο αγώνας με τα γραφικά του βίντεο (Kinovea)': 'The race with the graphics of the video (Kinovea)',
  'Ο αγώνας ανάμεσα στους φιναλίστ στο βίντεο: ': 'The race among the finalists on the video: ',
  'Ο αγώνας απέναντι στην αναφορά στο βίντεο': 'The race against the reference on the video',
  ' · καρέ στο ': ' · frame at ',
  'Τερματισμός στο βίντεο (Kinovea)': 'Finish on the video (Kinovea)',
  '(δεν βρέθηκε η εικόνα στο Drive)': '(the image was not found in the Drive)',
  // Γραφήματα
  'Γραφήματα': 'Charts',
  'Ταχύτητα ανά τμήμα (m/s)': 'Speed per segment (m/s)',
  'Συχνότητα χεριάς (κύκλοι/λεπτό)': 'Stroke rate (cycles/min)',
  'κύκλοι/λεπτό': 'cycles/min',
  'Μήκος χεριάς DPS (m/χεριά)': 'Distance per stroke DPS (m/stroke)',
  'm/χεριά': 'm/stroke',
  'Διαφορά χρόνου από PB και elite (s)': 'Time difference from PB and elite (s)',
  's (+ πιο αργά)': 's (+ slower)',
  'Δ από PB': 'Δ from PB',
  'Δ από elite': 'Δ from elite',
  'Συχνότητα – μήκος χεριάς – ταχύτητα': 'Stroke rate – distance per stroke – speed',
  'm/χεριά · m/s': 'm/stroke · m/s',
  'Συχνότητα': 'Stroke rate',
  'Μήκος χεριάς': 'Distance per stroke',
  'Ταχύτητα': 'Speed',
  'Καθαρή κολύμβηση: χρόνος και μεταβολή ταχύτητας': 'Clean swimming: time and speed change',
  'Μεταβολή ταχύτητας': 'Speed change',
  'Ανά 50{0}: χρόνος, χεριές και συχνότητα': 'Per 50{0}: time, strokes and stroke rate',
  's · χεριές': 's · strokes',
  'Swolf & ΔΑΚ ανά 50{0}': 'Swolf & SPI per 50{0}',
  'ΔΑΚ ανά 50{0}: PB – αγώνας – elite': 'SPI per 50{0}: PB – race – elite',
  'ΔΑΚ & ταχύτητα ανά 50{0}': 'SPI & speed per 50{0}',
  'Στροφές -5/+15{0}: PB – αγώνας – elite (s)': 'Turns -5/+15{0}: PB – race – elite (s)',
  'Στροφές τοίχος → +15{0}: PB – αγώνας – elite (s)': 'Turns wall → +15{0}: PB – race – elite (s)',
  'Στροφές: χρόνος -5/+15{0} και μέση ταχύτητα': 'Turns: -5/+15{0} time and average speed',
  'Χρόνος -5/+15': 'Time -5/+15',
  'Μέση ταχύτητα': 'Average speed',
  'Σύνθεση αγώνα': 'Race composition',
  'Φάσεις: PB – αγώνας – elite (s)': 'Phases: PB – race – elite (s)',
  'Εκκίνηση 0-15{0}: επίπεδα και αθλητής (s)': 'Start 0-15{0}: levels and swimmer (s)',
  'Επίπεδα 2015–2024': 'Levels 2015–2024',
  'Στροφή τοίχος → +15{0}: επίπεδα και αθλητής (s)': 'Turn wall → +15{0}: levels and swimmer (s)',
  'Στροφές μικτής: αθλητής και επίπεδα': 'IM turns: swimmer and levels',
  'Ολυμπ./Παγκ. 1ος': 'Olymp./World 1st',
  'Διαδρομές: ποσοστό του χρόνου': 'Legs: share of the time',
  'Συμμετοχή των στυλ στον χρόνο': 'Share of each stroke in the time',
  'Ανά 50{0}: αθλητής – μ.ο. τελικού – καλύτερος (s)': 'Per 50{0}: swimmer – average of the final – best (s)',
  // Τεχνική ανάλυση
  'Αντίδραση – πρώτη κίνηση': 'Reaction – first movement',
  'Χέρια φεύγουν από τον βατήρα': 'Hands leave the block',
  'Πίσω πόδι φεύγει': 'Back foot leaves',
  'Αποδέσμευση (μπροστινό πόδι)': 'Block release (front foot)',
  'Φάση βατήρα: πρώτη κίνηση → αποδέσμευση': 'Block phase: first movement → release',
  'Πτήση: αποδέσμευση → είσοδος': 'Flight: release → entry',
  'Είσοδος χεριών': 'Hand entry',
  'Απόσταση εισόδου χεριών': 'Hand entry distance',
  'Είσοδος κεφαλιού': 'Head entry',
  'Απόσταση εισόδου κεφαλιού': 'Head entry distance',
  'Προσέγγιση: -5 → τοίχος': 'Approach: -5 → wall',
  'Τελευταία χεριά → τοίχος': 'Last stroke → wall',
  'Απόσταση τελευταίας χεριάς από τον τοίχο': 'Distance of the last stroke from the wall',
  'Περιστροφή: αρχή → επαφή': 'Rotation: start → contact',
  'Επαφή στον τοίχο: επαφή → αποκόλληση': 'Wall contact: contact → push-off',
  'Χρόνος στα 5': 'Time at 5',
  'Χρόνος στα 10': 'Time at 10',
  'Χρόνος στα 15': 'Time at 15',
  'Τοίχος → +5': 'Wall → +5',
  'Τοίχος → +10': 'Wall → +10',
  'Τοίχος → +15': 'Wall → +15',
  'Ταχύτητα 0 → 5': 'Speed 0 → 5',
  'Ταχύτητα 5 → 10': 'Speed 5 → 10',
  'Ταχύτητα 10 → 15': 'Speed 10 → 15',
  'Υποβρύχια φάση (έως την έξοδο)': 'Underwater phase (to the breakout)',
  'Υποβρύχιοι δελφινισμοί': 'Underwater dolphin kicks',
  'Συχνότητα δελφινισμών': 'Kick rate',
  'Απόσταση ανά δελφινισμό': 'Distance per kick',
  'Απόσταση εξόδου (κεφάλι)': 'Breakout distance (head)',
  'Μέση ταχύτητα υποβρύχιας φάσης': 'Average speed of the underwater phase',
  'Μέση ταχύτητα υποβρύχιας φάσης (είσοδος → έξοδος)': 'Average speed of the underwater phase (entry → breakout)',
  'Μέση ταχύτητα αποδέσμευση → έξοδος': 'Average speed release → breakout',
  'Μέση ταχύτητα αποκόλληση → έξοδος': 'Average speed push-off → breakout',
  'Μέση ταχύτητα έξοδος → 15': 'Average speed breakout → 15',
  'Πρώτη χεριά μετά την έξοδο': 'First stroke after the breakout',
  'δελφ./s': 'kicks/s',
  'Γωνία: ': 'Angle: ',
  'Καλύτερη': 'Best',
  'Γωνίες': 'Angles',
  'Γωνία': 'Angle',
  'Μοίρες (°)': 'Degrees (°)',
  'Στιγμιότυπο': 'Snapshot',
  '(η εικόνα δεν έχει ανέβει ακόμη)': '(the image has not been uploaded yet)',
  'Τεχνική ανάλυση εκκίνησης και στροφών': 'Technical analysis of the start and the turns',
  'Εκκίνηση (χρόνοι από το σήμα)': 'Start (times from the signal)',
  'Στροφές (χρόνοι από την επαφή στον τοίχο)': 'Turns (times from the wall contact)',
  'Στιγμιότυπα και σχόλια': 'Snapshots and comments',
  'Τιμές ανά προσπάθεια (χρόνοι από το σήμα)': 'Values per attempt (times from the signal)',
  'Εκκινήσεις': 'Starts',
  'Τιμές ανά προσπάθεια (χρόνοι από την επαφή στον τοίχο)': 'Values per attempt (times from the wall contact)',
  'Δεδομένα των γραφημάτων (από τους πίνακες πιο πάνω)': 'Data of the charts (from the tables above)',
  'Προσπάθεια': 'Attempt',
  'Εκκινήσεις: χρόνοι από το σήμα': 'Starts: times from the signal',
  'Εκκινήσεις: χρόνοι στα 5 / 10 / 15{0} (s)': 'Starts: times at 5 / 10 / 15{0} (s)',
  'Στροφές: χρόνοι από την επαφή': 'Turns: times from the contact',
  'Στροφές: τοίχος → +5 / +10 / +15{0} (s)': 'Turns: wall → +5 / +10 / +15{0} (s)',
  'Έξοδος ({0})': 'Breakout ({0})',
  'Εκκινήσεις: υποβρύχια φάση': 'Starts: underwater phase',
  'Εκκινήσεις: δελφινισμοί και απόσταση εξόδου': 'Starts: dolphin kicks and breakout distance',
  'Στροφές: υποβρύχια φάση': 'Turns: underwater phase',
  'Στροφές: δελφινισμοί και απόσταση εξόδου': 'Turns: dolphin kicks and breakout distance',
  'Επαφή': 'Contact',
  'Περιστροφή': 'Rotation',
  'Στροφές: φάσεις της στροφής': 'Turns: phases of the turn',
  'Στροφές: χρόνος στροφής, επαφή και περιστροφή (s)': 'Turns: turn time, contact and rotation (s)',
  'δελφινισμοί': 'dolphin kicks',
  // Τιμές που έρχονται από το Kinovea στα ελληνικά (swimL_): στάδια και γεγονότα των στιγμιοτύπων, γωνίες, φάσεις, τελικός, φάσεις του αγώνα, φύλο
  'Στροφή': 'Turn',
  'Θέση ετοιμότητας': 'Ready position',
  'Φάση βατήρα': 'Block phase',
  'Αποδέσμευση': 'Release',
  'Πτήση': 'Flight',
  'Είσοδος στο νερό': 'Water entry',
  'Υποβρύχια φάση': 'Underwater phase',
  'Έξοδος από το νερό': 'Breakout',
  'Προσέγγιση': 'Approach',
  'Επαφή στον τοίχο': 'Wall contact',
  'Αποκόλληση': 'Push-off',
  'Σήμα εκκίνησης': 'Start signal',
  'Αντίδραση': 'Reaction',
  'Αποδέσμευση από τον βατήρα': 'Block release',
  'Αποκόλληση από τον τοίχο': 'Push-off from the wall',
  'Πρώτος δελφινισμός': 'First dolphin kick',
  'Τελευταία χεριά': 'Last stroke',
  'Πρώτη χεριά': 'First stroke',
  'Αρχή περιστροφής': 'Rotation start',
  'Γόνατο': 'Knee',
  'Ισχίο': 'Hip',
  'Κορμός': 'Trunk',
  'Αγκώνας': 'Elbow',
  'Ώμος': 'Shoulder',
  'Αστράγαλος': 'Ankle',
  'Κεφάλι': 'Head',
  'Γωνία εισόδου στο νερό': 'Water entry angle',
  'Γωνία ώθησης': 'Push-off angle',
  'Γωνία πτήσης': 'Flight angle',
  'Προκριματικός': 'Heats',
  'Ημιτελικός': 'Semi-final',
  'Τελικός': 'Final',
  'Ανδρών': 'Men',
  'Γυναικών': 'Women',
  'Περάσματα': 'Splits',
  'Μήκος κύκλου': 'Cycle length',
  'Αποκόλληση από τον βατήρα': 'Block release',
  '15μ. εκκίνηση': '15m start',
  'Έξοδος: χρόνος': 'Breakout: time',
  'Έξοδος: απόσταση': 'Breakout: distance',
  '5μ. πριν + 15μ. μετά': '5m before + 15m after',
  '15μ. μετά τον τοίχο': '15m after the wall',
  '5μ. πριν τον τοίχο': '5m before the wall',
  'Έξοδος: χρόνος από τον τοίχο': 'Breakout: time from the wall',
  'Τελευταία 5μ.': 'Last 5m',
  'χεριές': 'strokes',
  'κύκλοι/λ.': 'cycles/min',
  'μ./κύκλο': 'm/cycle',
  // 2.8.0: η πρώτη σελίδα του PDF «Με μια ματιά»
  'Νέο ατομικό ρεκόρ: {0} από τον καλύτερο χρόνο του αθλητή ({1}, {2}).': 'New personal best: {0} from the best time of the swimmer ({1}, {2}).',
  '{0} από τον καλύτερο χρόνο του αθλητή ({1}, {2}).': '{0} from the best time of the swimmer ({1}, {2}).',
  ' · η μεγαλύτερη διαφορά στο {0}–{1}{2} ({3})': ' · the largest difference in {0}–{1}{2} ({3})',
  'ΑΝΑΦΟΡΑ': 'REFERENCE',
  '{0} από την αναφορά {1} ({2}){3}.': '{0} from the reference {1} ({2}){3}.',
  '1ο μισό {0} · 2ο μισό {1} ({2}).': '1st half {0} · 2nd half {1} ({2}).',
  ' Μετά το 1ο 50: πιο γρήγορο το {0}–{1} ({2}), πιο αργό το {3}–{4} ({5}).': ' After the 1st 50: fastest {0}–{1} ({2}), slowest {3}–{4} ({5}).',
  'ΡΥΘΜΟΣ': 'PACING',
  '15{0} σε {1}': '15{0} in {1}',
  ' ({0} από την αναφορά)': ' ({0} from the reference)',
  'αντίδραση {0}': 'reaction {0}',
  'έξοδος από το νερό στα {0}{1}': 'breakout at {0}{1}',
  '{0} υποβρύχιοι δελφινισμοί': '{0} underwater dolphin kicks',
  'ΕΚΚΙΝΗΣΗ': 'START',
  'Στροφές (-5/+15): μέσος όρος {0} · η πιο γρήγορη στα {1}{2} ({3})': 'Turns (-5/+15): average {0} · fastest at {1}{2} ({3})',
  'Στροφή (-5/+15) στα {0}{1}: {2}': 'Turn (-5/+15) at {0}{1}: {2}',
  'Συχνότητα {0} κύκλοι/λεπτό': 'Stroke rate {0} cycles/min',
  'μήκος χεριάς {0} m': 'distance per stroke {0} m',
  ' · στο τελευταίο 50 η συχνότητα {0} κατά {1}': ' · in the last 50 the stroke rate {0} by {1}',
  'ανέβηκε': 'went up',
  'έπεσε': 'went down',
  'ΧΕΡΙΕΣ': 'STROKES',
  'ΤΑΧΥΤΗΤΑ': 'SPEED',
  'Η ταχύτητα της καθαρής κολύμβησης έπεσε {0}% από το καλύτερο τμήμα ({1}–{2}{3}: {4} m/s) στο τελευταίο ({5}–{6}{3}: {7} m/s).': 'The clean swimming speed fell {0}% from the best segment ({1}–{2}{3}: {4} m/s) to the last one ({5}–{6}{3}: {7} m/s).',
  'ΤΕΡΜΑΤΙΣΜΟΣ': 'FINISH',
  'Τελευταία 5{0}: {1}': 'Last 5{0}: {1}',
  ' · από την τελευταία χεριά στον τοίχο {0}': ' · from the last stroke to the wall {0}',
  'ΕΛΕΓΧΟΣ': 'CHECK',
  '{0} προειδοποιήσεις στα δεδομένα: δες την πλήρη αναφορά.': '{0} warnings in the data: see the full report.',
  'ΜΕ ΜΙΑ ΜΑΤΙΑ': 'AT A GLANCE',
  'Η πλήρης ανάλυση ακολουθεί στις επόμενες σελίδες': 'The full analysis follows on the next pages',
  'μέση ταχύτητα {0} m/s': 'average speed {0} m/s',
  'ΣΕ ΣΧΕΣΗ ΜΕ ΤΟ PB': 'VS PB',
  'χωρίς προηγούμενο αγώνα': 'no previous race',
  'ΣΕ ΣΧΕΣΗ ΜΕ ΤΗΝ ΑΝΑΦΟΡΑ': 'VS REFERENCE',
  'χωρίς αναφορά': 'no reference',
  '1Ο / 2Ο ΜΙΣΟ ({0}{1})': '1ST / 2ND HALF ({0}{1})',
  'διαφορά {0}': 'difference {0}',
  'σύνολο του αγώνα': 'whole race',
  'ΑΝΤΙΔΡΑΣΗ': 'REACTION',
  'ΕΚΚΙΝΗΣΗ 0-15{0}': 'START 0-15{0}',
  'από το σήμα': 'from the signal',
  'μ.ο. 50άρι': 'mean per 50',
  'ΣΤΡΟΦΕΣ -5/+15': 'TURNS -5/+15',
  'μέσος όρος (sec)': 'average (sec)',
  'ΤΕΛΕΥΤΑΙΑ 5{0}': 'LAST 5{0}',
  'Βασικά σημεία': 'Key points',
  'Ο τερματισμός': 'The finish',
  'Δεν υπάρχουν ακόμη αρκετά δεδομένα για τα βασικά σημεία.': 'Not enough data yet for the key points.',
  'Χρόνοι ανά σημείο ελέγχου': 'Times per checkpoint',
  'Χρόνοι ανά 50{0}': 'Times per 50{0}',
  'Χρόνοι ανά 100{0}': 'Times per 100{0}',
  'Ενδιάμεσος': 'Split',
  'Δ αναφοράς': 'Δ reference',
  'Χρόνος 15{0}': '15{0} time',
  'Τελευταία 5{0}': 'Last 5{0}',
  'Τελευταία 15{0}': 'Last 15{0}',
  'Χεριές του αγώνα': 'Strokes of the race',
  'Ακολουθεί η πλήρης ανάλυση του αγώνα · Swim Analysis {0}': 'The full analysis of the race follows · Swim Analysis {0}',
  'Χωρίς στροφές με χρόνους': 'No turns with times',
  'Στα {0}{1} (-5/+15)': 'At {0}{1} (-5/+15)',
  'στροφή {0}': 'turn {0}',
  'Μέσος όρος -5/+15': 'Average -5/+15',
  'Η πιο γρήγορη': 'Fastest',
  '{0} στα {1}{2}': '{0} at {1}{2}',
  'Η πιο αργή': 'Slowest',
  'Στροφές με χρόνο': 'Turns with a time',
  // 2.11.0: η σύντομη ανάλυση (3 σελίδες), τα σχόλια στο τέλος της πλήρους και η μία συχνότητα.
  'Δ PB': 'Δ PB',
  'όλα τα μήκη': 'all lengths',
  'Η εκκίνηση': 'The start',
  'Οι στροφές': 'The turns',
  'Η στροφή στα {0}{1}': 'The turn at {0}{1}',
  'Η κολύμβηση': 'The swimming',
  'Η κολύμβηση στα {0}–{1}{2}': 'The swimming at {0}–{1}{2}',
  'Διάδρομος {0}': 'Lane {0}',
  ' (ρεκόρ {0}{1})': ' (PB {0}{1})',
  'ίδιος χρόνος με το ρεκόρ': 'same time as the PB',
  'ίδιος χρόνος με την αναφορά': 'same time as the reference',
  '{0} πιο γρήγορα από το ρεκόρ': '{0} faster than the PB',
  '{0} πιο γρήγορα από την αναφορά': '{0} faster than the reference',
  '{0} πιο αργά από το ρεκόρ': '{0} slower than the PB',
  '{0} πιο αργά από την αναφορά': '{0} slower than the reference',
  '· από την αναφορά {0}': '· vs the reference {0}',
  '{0} κέρδισε τον περισσότερο χρόνο': '{0} gained the most time',
  '{0} έχασε τον περισσότερο χρόνο': '{0} lost the most time',
  'Το 2ο {1} ήταν {0} πιο αργό από το 1ο': 'The 2nd {1} was {0} slower than the 1st',
  'Το 2ο {1} ήταν {0} πιο γρήγορο από το 1ο': 'The 2nd {1} was {0} faster than the 1st',
  'η χαμηλότερη ταχύτητα κολύμβησης στα {0}{1} ({2} μ./δλ.)': 'the lowest swimming speed at {0}{1} ({2} m/s)',
  '{0} δελφινισμοί': '{0} kicks',
  'τα 15{0} σε {1}': '15{0} in {1}',
  'Εκκίνηση πιο γρήγορη από το ρεκόρ': 'Start faster than the PB',
  'Εκκίνηση πιο αργή από το ρεκόρ': 'Start slower than the PB',
  'η πιο γρήγορη στα {0}{1} ({2}), μέσος όρος {3}': 'the fastest at {0}{1} ({2}), average {3}',
  'στα {0}{1}: {2}': 'at {0}{1}: {2}',
  'Οι στροφές (−5/+15)': 'The turns (−5/+15)',
  'συχνότητα {0} κύκλοι/λεπτό': 'stroke rate {0} cycles/min',
  'μήκος χεριάς {0} μ.': 'distance per stroke {0} m',
  'ΔΑΚ {0}': 'SPI {0}',
  'Οι χεριές': 'The strokes',
  'ως τα 15{0}': 'up to 15{0}',
  'Από την αναφορά: {0}.': 'Vs the reference: {0}.',
  'Τα 15{0} σε {1}.': '15{0} in {1}.',
  'Ίδιος χρόνος {0} με το ρεκόρ.': 'Same time {0} as the PB.',
  'Ίδιος χρόνος {0} με την αναφορά.': 'Same time {0} as the reference.',
  'Κέρδος {0} {1} σε σχέση με το ρεκόρ.': 'Gain of {0} {1} compared with the PB.',
  'Κέρδος {0} {1} σε σχέση με την αναφορά.': 'Gain of {0} {1} compared with the reference.',
  'Απώλεια {0} {1} σε σχέση με το ρεκόρ.': 'Loss of {0} {1} compared with the PB.',
  'Απώλεια {0} {1} σε σχέση με την αναφορά.': 'Loss of {0} {1} compared with the reference.',
  'ΔΥΝΑΤΟ ΣΗΜΕΙΟ': 'STRENGTH',
  'ΝΑ ΠΡΟΣΕΞΟΥΜΕ': 'TO WATCH',
  'ΤΙ ΣΗΜΑΙΝΕΙ': 'WHAT IT MEANS',
  'στη στροφή (−5/+15)': 'in the turn (−5/+15)',
  'Η πιο γρήγορη στροφή στα {0}{1} ({2}) και η πιο αργή στα {3}{1} ({4}).': 'The fastest turn at {0}{1} ({2}) and the slowest at {3}{1} ({4}).',
  'σε όλες τις στροφές': 'over all turns',
  'στα τελευταία 5{0}': 'in the last 5{0}',
  'Τα τελευταία 5{0} σε {1}.': 'The last 5{0} in {1}.',
  'ρεκόρ {0}': 'PB {0}',
  'αναφορά {0}': 'reference {0}',
  'Μέση ταχύτητα καθαρής κολύμβησης {0} μ./δλ. ({1}).': 'Average clean swimming speed {0} m/s ({1}).',
  'Μέση ταχύτητα καθαρής κολύμβησης {0} μ./δλ.': 'Average clean swimming speed {0} m/s.',
  'Η πιο γρήγορη στα {0}{1} ({2}), η πιο αργή στα {3}{1} ({4}).': 'The fastest at {0}{1} ({2}), the slowest at {3}{1} ({4}).',
  'Από τα {0} στα {1}{2}: συχνότητα {3} → {4} κύκλοι/λεπτό, μήκος χεριάς {5} → {6} μ.': 'From {0} to {1}{2}: stroke rate {3} → {4} cycles/min, distance per stroke {5} → {6} m.',
  'Η πτώση της ταχύτητας έρχεται κυρίως από τη συχνότητα.': 'The drop in speed comes mainly from the stroke rate.',
  'Η πτώση της ταχύτητας έρχεται κυρίως από το μήκος χεριάς.': 'The drop in speed comes mainly from the distance per stroke.',
  'Στο ρεκόρ: συχνότητα {0}, μήκος χεριάς {1} μ. (μέσοι όροι).': 'In the PB: stroke rate {0}, distance per stroke {1} m (averages).',
  'Συχνότητα χεριών': 'Stroke rate',
  'πόσοι κύκλοι χεριών γίνονται σε ένα λεπτό (κύκλος = δύο χεριές στο ελεύθερο και στο ύπτιο, μία στην πεταλούδα και στο πρόσθιο).': 'how many stroke cycles are swum in one minute (a cycle = two strokes in freestyle and backstroke, one in butterfly and breaststroke).',
  'πόσα μέτρα προχωρά ο αθλητής με κάθε χεριά.': 'how many metres the swimmer travels with each stroke.',
  'Καθαρή κολύμβηση': 'Clean swimming',
  'τα τμήματα χωρίς εκκίνηση, στροφές και τερματισμό (από 15{0} μετά τον τοίχο έως 5{0} πριν τον επόμενο).': 'the segments without start, turns and finish (from 15{0} after the wall to 5{0} before the next one).',
  'χεριές και δευτερόλεπτα από τα 15{0} ως τον τοίχο, ανά 10μ.· όσο μικρότερος, τόσο πιο αποδοτικό το κολύμπι.': 'strokes and seconds from 15{0} to the wall, per 10 m; the lower, the more efficient the swimming.',
  'Στροφή −5/+15': 'Turn −5/+15',
  'ο χρόνος από 5{0} πριν έως 15{0} μετά τον τοίχο.': 'the time from 5{0} before to 15{0} after the wall.',
  'Ρεκόρ': 'PB',
  'ο καλύτερος χρόνος του αθλητή στο αγώνισμα ως την ημέρα του αγώνα, από τους αγώνες που έχουν ανάλυση: κάθε φάση συγκρίνεται με τον αγώνα εκείνο.': 'the swimmer\'s best time in the event up to the day of the race, among the races with an analysis: each phase is compared with that race.',
  'Αναφορά': 'Reference',
  'ο αγώνας σύγκρισης που διάλεξε ο αναλυτής (π.χ. ένας τελικός), ο ίδιος με το Δ στο βίντεο.': 'the comparison race chosen by the analyst (e.g. a final), the same as the Δ on the video.',
  'ΑΝΑΛΥΣΗ ΑΓΩΝΑ': 'RACE ANALYSIS',
  'Χωρίς προηγούμενο αγώνα στο αγώνισμα': 'No previous race in the event',
  'Νέο ατομικό ρεκόρ · πριν {0}': 'New PB · before {0}',
  'Ρεκόρ {0}': 'PB {0}',
  'Χωρίς αναφορά στον αγώνα': 'No reference in the race',
  'Τελικός χρόνος': 'Final time',
  'μέση ταχύτητα {0} μ./δλ.': 'average speed {0} m/s',
  'Σε σχέση με το ρεκόρ': 'Vs PB',
  'Σε σχέση με την αναφορά': 'Vs reference',
  '1ο / 2ο {0}{1}': '1st / 2nd {0}{1}',
  '2ο {0} πιο αργό κατά {1}': '2nd {0} slower by {1}',
  '2ο {0} πιο γρήγορο κατά {1}': '2nd {0} faster by {1}',
  'Πού κερδήθηκε και πού χάθηκε χρόνος': 'Where time was gained and lost',
  '↓ πιο γρήγορα': '↓ faster',
  '↑ πιο αργά': '↑ slower',
  'Ρεκόρ –': 'PB –',
  'Αναφορά {0}': 'Reference {0}',
  'Αναφορά –': 'Reference –',
  'Οι φάσεις αθροίζουν τον τελικό χρόνο.': 'The phases add up to the final time.',
  'το ρεκόρ ({0})': 'the PB ({0})',
  'την αναφορά ({0})': 'the reference ({0})',
  'Διαφορές σε δευτερόλεπτα (↓ κέρδος, ↑ απώλεια) σε σχέση με {0}.': 'Differences in seconds (↓ gain, ↑ loss) compared with {0}.',
  ' και ': ' and ',
  'Κάθε στροφή χωριστά στη σελίδα 2.': 'Each turn separately on page 2.',
  'Τα τρία σημεία του αγώνα': 'The three key points of the race',
  'Τα σημεία του αγώνα': 'The key points of the race',
  'Ανά {0}{1}': 'Per {0}{1}',
  'Με το ρεκόρ': 'Vs PB',
  'Με την αναφορά': 'Vs reference',
  'Συχνότητα (κύκλοι/λεπτό)': 'Stroke rate (cycles/min)',
  'Μήκος χεριάς (μ.)': 'Distance per stroke (m)',
  'ΔΑΚ: χεριές και δευτερόλεπτα από τα 15{0} ως τον τοίχο, ανά 10μ.· όσο μικρότερος, τόσο πιο αποδοτικό το κολύμπι.': 'SPI: strokes and seconds from 15{0} to the wall, per 10 m; the lower, the more efficient the swimming.',
  'Συνέχεια: εκκίνηση, στροφές, τερματισμός': 'Next: start, turns, finish',
  '{0} από το ρεκόρ': '{0} vs PB',
  '{0} από την αναφορά': '{0} vs reference',
  'Εκκίνηση, στροφές, τερματισμός': 'Start, turns, finish',
  'από το σήμα έως τα 15{0}': 'from the signal to 15{0}',
  'Σήμα': 'Signal',
  'ήχος εκκίνησης': 'start beep',
  'Είσοδος': 'Entry',
  'στα {0}{1}': 'at {0}{1}',
  'Έξοδος': 'Breakout',
  'Αντίδραση (δλ.)': 'Reaction (s)',
  'Στροφή στα {0}{1}': 'Turn at {0}{1}',
  'από 5{0} πριν έως 15{0} μετά τον τοίχο': 'from 5{0} before to 15{0} after the wall',
  '5{0} πριν τον τοίχο': '5{0} before the wall',
  'Τοίχος': 'Wall',
  'τα 5{0} σε {1}': 'the 5{0} in {1}',
  '{0} δλ.': '{0} s',
  'Τα 5{0} ως τον τοίχο': 'The 5{0} to the wall',
  'Χρόνος στροφής (δλ.)': 'Turn time (s)',
  'Τα 15{0} μετά τον τοίχο': 'The 15{0} after the wall',
  'Στροφή −5/+15{0}': 'Turn −5/+15{0}',
  '5{0} → τοίχος': '5{0} → wall',
  'Δελφ.': 'Kicks',
  '15{0} μετά': '15{0} after',
  ' (η πιο γρήγορη)': ' (fastest)',
  ' (η πιο αργή)': ' (slowest)',
  'Στροφές ({0})': 'Turns ({0})',
  'από 5{0} πριν έως 15{0} μετά κάθε τοίχο': 'from 5{0} before to 15{0} after each wall',
  'τα τελευταία 5{0}': 'the last 5{0}',
  'τελευταία 15{0}': 'last 15{0}',
  'τα 10{0} σε {1}': 'the 10{0} in {1}',
  '{0} δλ. πριν': '{0} s before',
  'Τελευταία χεριά → τοίχος (δλ.)': 'Last stroke → wall (s)',
  'Συνέχεια: κολύμβηση, ταχύτητα και χεριές': 'Next: swimming, speed and strokes',
  'Συχνότητα χεριών (κύκλοι/λεπτό)': 'Stroke rate (cycles/min)',
  'Μήκος χεριάς (μ. ανά χεριά)': 'Distance per stroke (m per stroke)',
  '{0}ο μήκος': 'Length {0}',
  'Κολύμβηση: ταχύτητα και χεριές': 'Swimming: speed and strokes',
  'Ταχύτητα καθαρής κολύμβησης (μ./δλ.)': 'Clean swimming speed (m/s)',
  'Πώς βγαίνει η ταχύτητα: συχνότητα × μήκος χεριάς': 'Where the speed comes from: stroke rate × distance per stroke',
  'Δεν υπάρχουν ακόμη χρόνοι καθαρής κολύμβησης (π.χ. 25, 35 ή 45μ.) για τα γραφήματα αυτής της σελίδας.': 'There are no clean swimming times yet (e.g. 25, 35 or 45 m) for the charts of this page.',
  'Οι όροι με απλά λόγια': 'The terms in plain words',
  'Ακολουθεί η πλήρης ανάλυση με όλους τους πίνακες': 'The full analysis with all the tables follows',
  'Νέο ατομικό ρεκόρ: {0} πιο γρήγορα από τον προηγούμενο καλύτερο χρόνο ({1}{2}).': 'New PB: {0} faster than the previous best time ({1}{2}).',
  '{0} από το ατομικό ρεκόρ ({1}{2}).': '{0} vs the PB ({1}{2}).',
  'Πιο γρήγορα από την αναφορά «{0}» κατά {1}.': 'Faster than the reference "{0}" by {1}.',
  '{0} από την αναφορά «{1}» ({2}).': '{0} vs the reference "{1}" ({2}).',
  'Η ταχύτητα της καθαρής κολύμβησης έπεσε {0}% από τα {1}{2} ({3} μ./δλ.) στα {4}{2} ({5} μ./δλ.).': 'The clean swimming speed dropped {0}% from {1}{2} ({3} m/s) to {4}{2} ({5} m/s).',
  'Σταθερή ταχύτητα κολύμβησης ως το τέλος (πτώση κάτω από 3%).': 'Steady swimming speed to the end (drop under 3%).',
  'Η συχνότητα των χεριών έπεσε από {0} σε {1} κύκλους/λεπτό στο 2ο {2}.': 'The stroke rate dropped from {0} to {1} cycles/min in the 2nd {2}.',
  'Σταθερές χεριές: συχνότητα {0} → {1} κύκλοι/λεπτό, μήκος χεριάς {2} → {3} μ.': 'Steady strokes: stroke rate {0} → {1} cycles/min, distance per stroke {2} → {3} m.',
  'Σχόλια': 'Comments',
  'Τι έγινε καλά, τι να προσέξουμε και τι σημαίνουν οι τιμές του αγώνα': 'What went well, what to watch and what the values of the race mean',
  'Τι έγινε καλά': 'What went well',
  'Τι να προσέξουμε': 'What to watch',
  'Επεξήγηση': 'Explanation',
  'χρόνος στροφής {0} δλ.': 'turn time {0} s',
  '{0}: συχνότητα {1} κύκλοι/λεπτό, μήκος χεριάς {2} μ.': '{0}: stroke rate {1} cycles/min, distance per stroke {2} m',
  'τα 15{1} μετά τον τοίχο σε {0}': '15{1} after the wall in {0}',
  'τελευταία χεριά {0} δλ. πριν τον τοίχο': 'last stroke {0} s before the wall',
  'η συχνότητα των χεριών έπεσε από {0} σε {1} κύκλους/λεπτό': 'the stroke rate dropped from {0} to {1} cycles/min',
  'η συχνότητα των χεριών ανέβηκε από {0} σε {1} κύκλους/λεπτό': 'the stroke rate rose from {0} to {1} cycles/min',
  'το μήκος χεριάς έπεσε από {0} σε {1} μ.': 'the distance per stroke dropped from {0} to {1} m',
  'το μήκος χεριάς ανέβηκε από {0} σε {1} μ.': 'the distance per stroke rose from {0} to {1} m',
  // 2.12.0: η σύντομη και η πλήρης ανάλυση σε δύο χωριστά αρχεία.
  ' - Σύντομη ανάλυση': ' - Short analysis',
  // 2.13.0: οι αξιολογήσεις τεχνικής
  'Αξιολόγηση τεχνικής': 'Technique evaluation',
  'ναι': 'yes',
  'όχι': 'no',
  'Σύνολο {0}/{1}': 'Total {0}/{1}',
  ' (βαθμολογήθηκαν {0})': ' ({0} scored)',
  'Λάθη που υπάρχουν: {0} από {1}': 'Errors present: {0} of {1}',
  ' (από {0} επίπεδα, 1 = καλύτερο)': ' (of {0} levels, 1 = best)',
  'Σημείο': 'Point',
  'Αποτέλεσμα': 'Result',
  'Μέτρηση': 'Measured',
  'Τι να διορθώσει': 'What to correct',
  'στόχος ': 'target ',
  '🤖 = από τις μετρήσεις του προγράμματος, χωρίς επιβεβαίωση του προπονητή.': '🤖 = from the program\'s measurements, not confirmed by the coach.',
  'Τα λάθη στο βίντεο': 'The errors on the video',
  'Πρόοδος: {0}': 'Progress: {0}',
  'Ημερομηνία': 'Date',
  'Βαθμολογήθηκαν': 'Scored',
  'Λάθη': 'Errors',
  'Η σύντομη ανάλυση δεν έγινε.': 'The short analysis could not be made.',
  // 2.16.0: το report που προσαρμόζεται σε ό,τι έχει η ανάλυση, οι ενιαίες λίστες, η ταχύτητα ανά τμήμα
  'Τα {0} σημεία με απάντηση (η λίστα έχει {1}).': 'The {0} points answered (the list has {1}).',
  'Κανένα σημείο δεν βαθμολογήθηκε ακόμη.': 'No point scored yet.',
  'TECHNICAL ANALYSIS · ΑΞΙΟΛΟΓΗΣΗ ΤΕΧΝΙΚΗΣ': 'TECHNICAL ANALYSIS · TECHNIQUE EVALUATION',
  'ΑΞΙΟΛΟΓΗΣΕΙΣ': 'EVALUATIONS',
  '{0} σημεία βαθμολογήθηκαν': '{0} points scored',
  'ΣΩΣΤΑ (%)': 'DONE WELL (%)',
  '{0} από {1}': '{0} of {1}',
  'ΛΑΘΗ': 'ERRORS',
  'προς διόρθωση': 'to correct',
  'ΕΠΙΠΕΔΟ': 'LEVEL',
  '1 = καλύτερο': '1 = best',
  'ΣΤΙΓΜΙΟΤΥΠΑ': 'SNAPSHOTS',
  'με σχόλια': 'with comments',
  'Εκκινήσεις: ταχύτητα ανά τμήμα': 'Starts: speed per segment',
  'Εκκινήσεις: ταχύτητα ανά τμήμα 0–5–10–15 (m/s)': 'Starts: speed per segment 0–5–10–15 (m/s)',
  'Στροφές: ταχύτητα ανά τμήμα': 'Turns: speed per segment',
  'Στροφές: ταχύτητα ανά τμήμα τοίχος → +5 → +10 → +15 (m/s)': 'Turns: speed per segment wall → +5 → +10 → +15 (m/s)',
  // 2.17.0: η τεχνική ανάλυση σε νέα μορφή και η σύγκριση με προηγούμενη ανάλυση και elite
  'Ταχύτητα προσέγγισης (-5 → τοίχος)': 'Approach speed (-5 → wall)',
  '{0} στροφές': '{0} turns',
  '{0} εκκινήσεις': '{0} starts',
  'Λείπει το id της ανάλυσης.': 'The id of the analysis is missing.',
  'Η ανάλυση δεν είναι ακόμη στο Google Sheet: στείλε την πρώτα.': 'The analysis is not in the Google Sheet yet: send it first.',
  'Μόνο μια ανάλυση τεχνικής (προπόνηση) γίνεται elite αναφορά τεχνικής.': 'Only a technique analysis (training) can become an elite technique reference.',
  'πισίνα {0} μ.': 'pool {0} m',
  'Ταχύτητα ανά 5{0}': 'Speed per 5{0}',
  'Όλα τα νούμερα της στροφής': 'All the numbers of the turn',
  'Όλα τα νούμερα της εκκίνησης': 'All the numbers of the start',
  'χρόνοι από την επαφή στον τοίχο (0)': 'times from the wall contact (0)',
  'χρόνοι από το σήμα (0)': 'times from the start signal (0)',
  'μέσος όρος {0} στροφών': 'mean of {0} turns',
  'μέσος όρος {0} εκκινήσεων': 'mean of {0} starts',
  'Προηγούμενη': 'Previous',
  'Δ {0}': 'Δ {0}',
  'Δ elite': 'Δ elite',
  '-5{0} → τοίχος': '-5{0} → wall',
  'τοίχος → έξοδος': 'wall → breakout',
  'έξοδος → +15{0}': 'breakout → +15{0}',
  'τοίχος → +15{0}': 'wall → +15{0}',
  'αποδέσμευση → έξοδος': 'release → breakout',
  'έξοδος → 15{0}': 'breakout → 15{0}',
  'αποδέσμευση → 15{0}': 'release → 15{0}',
  'τοίχος → +5{0}': 'wall → +5{0}',
  'Ταχύτητα ανά τμήμα της στροφής (m/s)': 'Speed per segment of the turn (m/s)',
  'Ταχύτητα ανά τμήμα της εκκίνησης (m/s)': 'Speed per segment of the start (m/s)',
  'Στροφή: ταχύτητα ανά τμήμα (m/s)': 'Turn: speed per segment (m/s)',
  'Εκκίνηση: ταχύτητα ανά τμήμα (m/s)': 'Start: speed per segment (m/s)',
  'Θέση στα Επίπεδα · {0}': 'Position in the levels · {0}',
  '0 → 15{0} (σήμα)': '0 → 15{0} (signal)',
  '{0} (σήμερα)': '{0} (today)',
  'Δ ως το «{0}»': 'Δ to «{0}»',
  'τελ. χεριά → αποκόλληση': 'last stroke → push-off',
  'όλη η στροφή': 'the whole turn',
  'ΤΟΙΧΟΣ → +15{0}': 'WALL → +15{0}',
  'από την επαφή': 'from the contact',
  'ΑΠΟΔΕΣΜΕΥΣΗ': 'RELEASE',
  'ΣΤΑ 15{0}': 'AT 15{0}',
  'ΕΙΣΟΔΟΣ': 'ENTRY',
  'ΕΙΣΟΔΟΣ ΚΕΦΑΛΙΟΥ': 'HEAD ENTRY',
  '{0} από τον τοίχο': '{0} from the wall',
  'υποβρύχιοι': 'underwater',
  'μ.ό. {0} · καλύτερη {1}': 'mean of {0} · best {1}',
  'μ.ό. {0} προσπαθειών': 'mean of {0} attempts',
  'ΑΞΙΟΛΟΓΗΣΗ': 'EVALUATION',
  'σωστά · {0}%': 'done well · {0}%',
  'elite: χωρίς αξιολόγηση': 'elite: no evaluation',
  'με {0} ({1})': 'with {0} ({1})',
  'με elite: {0}': 'with elite: {0}',
  'Σύγκριση ': 'Comparison ',
  'Δ = σήμερα − σύγκριση · πράσινο: καλύτερα · κόκκινο: χειρότερα · γκρι: χωρίς «καλύτερο» (π.χ. πόσοι δελφινισμοί) · —: δεν υπάρχει τιμή': 'Δ = today − comparison · green: better · red: worse · grey: no "better" (e.g. how many kicks) · —: no value',
  'Οι φάσεις της στροφής': 'The phases of the turn',
  'Οι φάσεις της εκκίνησης': 'The phases of the start',
  'Οι φάσεις': 'The phases',
  'τα στιγμιότυπα σε κάθε γεγονός, με τα σχόλια': 'the snapshots at each event, with the comments',
  'η ίδια στιγμή δίπλα-δίπλα': 'the same moment side by side',
  'χωρίς στιγμιότυπο σε αυτό το γεγονός': 'no snapshot at this event',
  'χωρίς elite καρέ': 'no elite frame',
  '(χωρίς εικόνα)': '(no image)',
  'ο αριθμός είναι το σημείο της αξιολόγησης': 'the number is the point of the evaluation',
  'Αθλήτρια': 'Athlete',
  'την ίδια αθλήτρια': 'the same athlete',
  'τον ίδιο αθλητή': 'the same athlete',
  'Σήμερα': 'Today',
  ' (πριν)': ' (before)',
  'Εκκινήσεις & στροφές': 'Starts & turns',
  'Εκκινήσεις: τιμές ανά προσπάθεια (χρόνοι από το σήμα)': 'Starts: values per attempt (times from the signal)',
  'Στροφές: τιμές ανά προσπάθεια (χρόνοι από την επαφή στον τοίχο)': 'Turns: values per attempt (times from the wall contact)',
  'Σημειώσεις': 'Notes',
  'Μετά την έξοδο': 'After the breakout',
  'Χρόνοι από τον τοίχο': 'Times from the wall',
  'Χρόνοι από το σήμα': 'Times from the signal',
  'Βατήρας': 'Block',
  'Πτήση και είσοδος': 'Flight and entry',
  'Από τον τοίχο': 'From the wall',
  'Από τα -5{0}': 'From -5{0}',
  'Από το σήμα': 'From the signal',
  'Χρόνοι (s)': 'Times (s)',
  // 2.18.0: ο πίνακας της εκκίνησης και της στροφής στην αναφορά της τεχνικής
  'Ο πίνακας της στροφής (Kinovea)': 'The panel of the turn (Kinovea)',
  'Ο πίνακας της εκκίνησης (Kinovea)': 'The panel of the start (Kinovea)',
  'η καλύτερη από {0} στροφές': 'the best of {0} turns',
  'η καλύτερη από {0} εκκινήσεις': 'the best of {0} starts'
};

// ===================== (2.29.0) Οι σειρές της ημέρας για τη συντόμευση «Σειρά» του iPhone =====================
//
// Η συντόμευση στέλνει { action: 'heats', token, date? (yyyy-MM-dd, αλλιώς σήμερα), competition? (κωδικός αγώνα των live) } και
// παίρνει { ok, date, count, competitions, heats }: heats = «ώρα · αγώνισμα · σειρά» → «KSW2;αγώνας;σειρά;ημέρα;τίτλος» (ο τίτλος
// σε base64url του UTF-8: η ετικέτα QR μένει σε λατινικούς χαρακτήρες και διαβάζεται ίδια σε κάθε υπολογιστή). Η πρώτη γραμμή,
// «↻ Ενημέρωση λίστας» → «UPDATE», ξαναφέρνει τη λίστα. Πατώντας μια σειρά, η συντόμευση προσθέτει την ώρα της στιγμής, φτιάχνει
// την ετικέτα QR στη Συλλογή και ανοίγει την κάμερα· το Kinovea (2.43.0) δίνει στο βίντεο που ακολουθεί αυτή τη σειρά.
// Μόνο το πρόγραμμα των live (αγωνίσματα, σειρές, ώρες), χωρίς ονόματα αθλητών.
//
// 2.29.1: το iPhone δεν κρατά τη σειρά των κλειδιών ενός λεξικού (η λίστα έβγαινε ανακατεμένη), οπότε το heats έχει και το κλειδί
// «list»: οι γραμμές με τη σειρά της ώρας, πρώτη η «↻ Ενημέρωση λίστας». Η «Σειρά» δείχνει το list και παίρνει τον κωδικό της γραμμής
// που πατήθηκε από το ίδιο λεξικό. Η γραμμή λέει «ώρα · σειρά · αγώνισμα»: το iPhone κόβει τις μεγάλες γραμμές και η σειρά (ο αριθμός)
// είναι αυτό που ξεχωρίζει τις γραμμές της ίδιας ώρας. Χωρίς τελεία στη γραμμή (το iPhone διαβάζει το «a.b» ως «b μέσα στο a»): στη
// θέση της το «․» (U+2024) που φαίνεται ίδιο. Ο τίτλος μέσα στον κωδικό μένει όπως στο 2.29.0. Η «⚠ Καμία σειρά…» ξαναφέρνει τη
// λίστα (UPDATE).
//
// 2.29.2: σε μέρα με πολλούς αγώνες στα live (π.χ. Σάββατο με αγώνες συλλόγων σε όλη την Ελλάδα) οι σειρές όλων έβγαιναν μαζί, με
// το όνομα του αγώνα σε κάθε γραμμή. Το meets δίνει ένα λεξικό ανά αγώνα, ίδιο με το heats αλλά μόνο με τις σειρές εκείνου και
// χωρίς το όνομά του στη γραμμή: η «Σειρές» ρωτά μία φορά «Ποιος αγώνας;» και κρατά μόνο αυτόν, οπότε η «Σειρά» (ίδια) δείχνει μόνο
// τις σειρές του. Το heats (όλοι οι αγώνες) μένει για όποια «Σειρές» δεν άλλαξε, τώρα κατά αγώνα και όχι ανακατεμένο.
//
// 2.29.3: το «Ποιος αγώνας;» έδειχνε κάθε αγώνα με τα περιεχόμενα του λεξικού του (το iPhone δείχνει το όνομα μόνο όταν η τιμή είναι
// κείμενο), οπότε η τιμή κάθε αγώνα στο meets είναι τώρα το λεξικό του ως κείμενο JSON: η λίστα δείχνει τα ονόματα, η «Σειρές»
// αποθηκεύει το κείμενο στο kinovea-seires.json και η «Σειρά» το διαβάζει όπως πριν («Λήψη λεξικού από είσοδο»). Καμία αλλαγή στις
// συντομεύσεις.
//
// 2.29.4: ο τίτλος κόβεται μετά από ~22 χαρακτήρες, οπότε δύο αγώνες με την ίδια αρχή φαίνονταν ίδιοι: τώρα «αρχή … το κομμάτι που
// τους ξεχωρίζει» (swimMeetTitles_), και το κείμενο κάθε αγώνα αρχίζει με «N σειρές · ώρες» (ένα κλειδί → INFO που η «Σειρά» δεν
// δείχνει), που φαίνεται από κάτω αντί για «{"↻ Ενημέρωση λίστας":"UPDATE…».

var SWIM_KOE_LIVE_ = 'https://live.koe.org.gr';
var SWIM_HEATS_UPDATE_ = '↻ Ενημέρωση λίστας';
var SWIM_HEATS_LIST_ = 'list';
var SWIM_HEATS_DOT_ = '\u2024';

function swimHeats_(req) {
  var tz = 'Europe/Athens';
  var day = String((req && req.date) || '').trim() || Utilities.formatDate(new Date(), tz, 'yyyy-MM-dd');
  if (!/^\d{4}-\d{2}-\d{2}$/.test(day))
    return { ok: false, version: SWIM_VERSION, error: swimT_('Λάθος ημερομηνία (yyyy-MM-dd): ') + day };

  var wanted = String((req && req.competition) || '').trim();
  var cache = CacheService.getScriptCache();
  // Νέο κλειδί σε κάθε αλλαγή της απάντησης (2.29.1: list, 2.29.2: meets, 2.29.3: οι αγώνες ως κείμενο), ώστε μια παλιά απάντηση
  // στο cache να μη δοθεί.
  var cacheKey = 'swimHeats5|' + day + '|' + wanted;
  var hit = cache.get(cacheKey);
  if (hit) {
    try { return JSON.parse(hit); } catch (e) { /* ξανά από τα live */ }
  }

  var comps = wanted ? [{ code: wanted, name: '' }] : swimKoeCompetitionsOn_(day);
  var units = [];
  comps.forEach(function (c, ci) {
    swimKoeUnitsOn_(c, day).forEach(function (u) {
      u.ci = ci;
      units.push(u);
    });
  });

  // Κατά αγώνα (πρώτος αυτός με την πιο πρωινή σειρά), και σε κάθε αγώνα με τη σειρά της ώρας (όσες τη δίνουν τα live), αλλιώς
  // με τη σειρά του προγράμματος. (2.29.1: μόνο με την ώρα, οπότε οι σειρές πολλών αγώνων έβγαιναν ανακατεμένες.)
  var first = {};
  units.forEach(function (u) {
    if (!(u.ci in first) || u.time < first[u.ci]) first[u.ci] = u.time;
  });
  units.sort(function (a, b) {
    if (a.ci !== b.ci) return first[a.ci] !== first[b.ci] ? (first[a.ci] < first[b.ci] ? -1 : 1) : a.ci - b.ci;
    if (a.time !== b.time) return a.time < b.time ? -1 : 1;
    return a.order - b.order;
  });

  // «Ποιος αγώνας;»: ο τίτλος είναι το όνομα του αγώνα (2.29.4: με το κομμάτι που τον ξεχωρίζει από έναν άλλο με την ίδια αρχή, γιατί
  // το iPhone κόβει τους μεγάλους τίτλους) και από κάτω η αρχή του κειμένου της τιμής, «N σειρές · πρώτη–τελευταία ώρα».
  var held = [];
  comps.forEach(function (c, ci) {
    var mine = units.filter(function (u) { return u.ci === ci; });
    if (mine.length) held.push({ name: String(c.name || swimT_('Αγώνας ') + c.code).trim(), units: mine });
  });
  var titles = swimMeetTitles_(held.map(function (h) { return h.name; }));
  var meets = {};
  held.forEach(function (h, i) {
    var key = titles[i];
    for (var n = 2; meets[key]; n++) key = titles[i] + ' (' + n + ')';
    var dict = {};
    dict[swimMeetAbout_(h.units)] = 'INFO';
    var lines = swimHeatsLines_(h.units, day, false);
    Object.keys(lines).forEach(function (k) { dict[k] = lines[k]; });
    meets[key] = JSON.stringify(dict);
  });
  if (!held.length) meets[swimHeatsNone_(day)] = JSON.stringify(swimHeatsLines_([], day, false));

  var out = {
    ok: true,
    version: SWIM_VERSION,
    date: day,
    count: units.length,
    competitions: comps.map(function (c) { return c.name || c.code; }),
    heats: swimHeatsLines_(units, day, comps.length > 1),
    meets: meets
  };
  try { cache.put(cacheKey, JSON.stringify(out), 300); } catch (e) { /* πολύ μεγάλη απάντηση: χωρίς cache */ }
  return out;
}

/**
 * (2.29.2) Το λεξικό που διαβάζει η «Σειρά»: «list» = οι γραμμές με τη σειρά τους (πρώτη η «↻ Ενημέρωση λίστας» → UPDATE) και
 * γραμμή → κωδικός της ετικέτας. withComp: το όνομα του αγώνα στη γραμμή και στον τίτλο (όταν η λίστα έχει πολλούς αγώνες).
 */
function swimHeatsLines_(units, day, withComp) {
  var dict = {};
  var list = [SWIM_HEATS_UPDATE_];
  dict[SWIM_HEATS_UPDATE_] = 'UPDATE';
  var used = {};
  used[SWIM_HEATS_UPDATE_] = used[SWIM_HEATS_LIST_] = true;
  units.forEach(function (u, i) {
    var comp = withComp && u.compName ? u.compName : '';
    var label = u.label + (comp ? ' · ' + comp : '');
    var head = u.time || ('0' + (i + 1)).slice(-2);
    var shown = [head, u.round, u.event, u.cat, comp].filter(function (x) { return x; }).join(' · ').replace(/\./g, SWIM_HEATS_DOT_);
    var key = shown;
    for (var n = 2; used[key]; n++) key = shown + ' (' + n + ')';
    used[key] = true;
    dict[key] = ['KSW2', u.comp, u.unit, day, Utilities.base64EncodeWebSafe(label, Utilities.Charset.UTF_8)].join(';');
    list.push(key);
  });
  if (!units.length) {
    var none = swimHeatsNone_(day);
    dict[none] = 'UPDATE';
    list.push(none);
  }
  dict[SWIM_HEATS_LIST_] = list;
  return dict;
}

/**
 * (2.29.4) Οι τίτλοι του «Ποιος αγώνας;». Το iPhone κόβει τον τίτλο μετά από ~22 χαρακτήρες, οπότε δύο αγώνες με την ίδια αρχή στο
 * όνομα (π.χ. «… Αγωνιστικά» και «… Προαγωνιστικά») φαίνονταν ίδιοι. Όταν ένας άλλος αγώνας της ημέρας έχει τους ίδιους πρώτους 12+
 * χαρακτήρες: η αρχή του ονόματος (ολόκληρες λέξεις, ως 14 χαρακτήρες) + « … » + το όνομα από τη λέξη όπου τα δύο χωρίζουν.
 */
function swimMeetTitles_(names) {
  return names.map(function (name, i) {
    var shared = 0;
    names.forEach(function (other, j) {
      if (j === i) return;
      var k = 0;
      while (k < name.length && k < other.length && name.charAt(k) === other.charAt(k)) k++;
      if (k > shared) shared = k;
    });
    if (shared < 12) return name;
    var cut = name.lastIndexOf(' ', Math.min(shared, name.length - 1)) + 1;
    var tail = name.slice(cut).trim();
    var words = name.split(/\s+/);
    var head = words[0];
    for (var w = 1; w < words.length && (head + ' ' + words[w]).length <= 14; w++) head += ' ' + words[w];
    if (!tail || cut <= head.length + 1) return name;
    return head + ' … ' + tail;
  });
}

/** (2.29.4) «41 σειρές · 09:00–13:10»: η αρχή του κειμένου ενός αγώνα, που το iPhone δείχνει κάτω από τον τίτλο του. */
function swimMeetAbout_(units) {
  var times = units.map(function (u) { return u.time; }).filter(function (t) { return t; }).sort();
  var about = units.length + (units.length === 1 ? swimT_(' σειρά') : swimT_(' σειρές'));
  if (times.length) about += ' · ' + (times[0] === times[times.length - 1] ? times[0] : times[0] + '–' + times[times.length - 1]);
  return about;
}

/** «⚠ Καμία σειρά στα live για 2026-12-25»: πατώντας την, η λίστα ξανάρχεται (UPDATE). */
function swimHeatsNone_(day) {
  return ('⚠ ' + swimT_('Καμία σειρά στα live για ') + day).replace(/\./g, SWIM_HEATS_DOT_);
}

/** Οι αγώνες κολύμβησης των live της ΚΟΕ που κρατούν την ημέρα (yyyy-MM-dd): [{ code, name }]. */
function swimKoeCompetitionsOn_(day) {
  var year = Number(day.slice(0, 4));
  var found = [];
  var seen = {};
  // Η αγωνιστική περίοδος ενός αγώνα είναι η χρονιά που τελειώνει: ο Δεκέμβριος ανήκει στην επόμενη.
  [year, year + 1].forEach(function (season) {
    var o = swimKoeGet_('/api-gen/Organizations?RacingSeason=' + season + '&SportCode=1');
    var list = (o && o.Organizations) || [];
    list.forEach(function (t) {
      if (Number(t.SportCode) !== 1) return;
      var code = String(t.CompetitionCode || '').trim();
      var from = swimKoeWhen_(t.DateOfStart).day;
      var to = swimKoeWhen_(t.DateOfEnd).day || from;
      if (!code || seen[code] || !from || day < from || day > to) return;
      seen[code] = true;
      found.push({ code: code, name: String(t.Description || t.Description_ENG || '').trim() });
    });
  });
  return found;
}

/** Οι σειρές ενός αγώνα την ημέρα: [{ comp, compName, unit, time ('HH:mm' ή ''), order, label, event, cat, round }]. */
function swimKoeUnitsOn_(c, day) {
  var o = swimKoeGet_('/api/Schedules?OrganizationID=&CompetitionCode=' + encodeURIComponent(c.code));
  var out = [];
  var order = 0;
  ((o && o.Schedules) || []).forEach(function (s) {
    var list = (s && s.Schedules && s.Schedules.Schedule) || [];
    if (!Array.isArray(list)) list = [list];
    list.forEach(function (t) {
      order++;
      var unit = String((t && t.UnitCode) || '').trim();
      var when = swimKoeWhen_(t && t.StartDate);
      if (!unit || when.day !== day) return;
      var p = swimHeatParts_(t);
      if (!p) return;
      out.push({ comp: c.code, compName: c.name, unit: unit, time: when.time, order: order, label: swimHeatJoin_(p),
        event: p.event, cat: p.cat, round: p.round });
    });
  });
  return out;
}

/** Ημέρα ('yyyy-MM-dd') και ώρα ('HH:mm', '' όταν δεν δίνεται) της Ελλάδας από μια ημερομηνία των live. */
function swimKoeWhen_(text) {
  var s = String(text || '').trim();
  var m = s.match(/^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2}))?/);
  if (!m) {
    var g = s.match(/^(\d{1,2})[\/.](\d{1,2})[\/.](\d{4})(?:\s+(\d{1,2}):(\d{2}))?/);
    if (!g) return { day: '', time: '' };
    var gt = g[4] ? ('0' + g[4]).slice(-2) + ':' + g[5] : '';
    return { day: g[3] + '-' + ('0' + g[2]).slice(-2) + '-' + ('0' + g[1]).slice(-2), time: gt === '00:00' ? '' : gt };
  }

  var hasTime = !!m[4] && (m[4] + ':' + m[5]) !== '00:00';
  // Ώρα με ζώνη (Z, +02:00): η ώρα της Ελλάδας.
  if (/(Z|[+-]\d{2}:?\d{2})$/.test(s)) {
    var d = new Date(s);
    if (!isNaN(d.getTime())) {
      var tz = 'Europe/Athens';
      return { day: Utilities.formatDate(d, tz, 'yyyy-MM-dd'), time: hasTime ? Utilities.formatDate(d, tz, 'HH:mm') : '' };
    }
  }
  return { day: m[1] + '-' + m[2] + '-' + m[3], time: hasTime ? m[4] + ':' + m[5] : '' };
}

/** «200 Ελεύθερο Γυναικών · Τελικός Α» από μια σειρά του προγράμματος των live ('' όταν δεν είναι αγώνισμα). */
function swimHeatLabel_(t) {
  var p = swimHeatParts_(t);
  return p ? swimHeatJoin_(p) : '';
}

/** «αγώνισμα · κατηγορία · σειρά», χωρίς τα κενά μέρη. */
function swimHeatJoin_(p) {
  return [p.event, p.cat, p.round].filter(function (x) { return x; }).join(' · ');
}

/** (2.29.1) Τα μέρη του τίτλου μιας σειράς των live: { event: «200 Ελεύθερο Γυναικών», cat: «Juniors» ή '', round: «Τελικός Α» ή '' }
 *  (null όταν δεν είναι αγώνισμα). */
function swimHeatParts_(t) {
  var plain = swimHeatPlain_(String(t.Event_Description_ENG || t.Event_Description || '')).toUpperCase();
  var relay = plain.match(/(\d+)\s*[XΧ]\s*(\d+)\s*M/);
  var single = plain.match(/(\d+)\s*M/);
  var dist = relay ? relay[1] + 'x' + relay[2] : (single ? single[1] : '');
  if (!dist) return null;

  var mixedWord = plain.indexOf('ΜΙΚΤ') >= 0 || plain.indexOf('ΜΕΙΚΤ') >= 0;
  var style = '';
  if (plain.indexOf('MEDLEY') >= 0 || (mixedWord && (plain.indexOf('ΑΤΟΜΙΚ') >= 0 || plain.indexOf('ΟΜΑΔΙΚ') >= 0))) style = 'Μικτή';
  else if (plain.indexOf('BACK') >= 0 || plain.indexOf('ΥΠΤΙΟ') >= 0) style = 'Ύπτιο';
  else if (plain.indexOf('BREAST') >= 0 || plain.indexOf('ΠΡΟΣΘΙΟ') >= 0) style = 'Πρόσθιο';
  else if (plain.indexOf('FLY') >= 0 || plain.indexOf('ΠΕΤΑΛΟΥΔΑ') >= 0) style = 'Πεταλούδα';
  else if (plain.indexOf('FREE') >= 0 || plain.indexOf('ΕΛΕΥΘΕΡΟ') >= 0) style = 'Ελεύθερο';
  else if (mixedWord) style = 'Μικτή';

  var g = String(t.GenderCode_ENG || '').trim().toUpperCase();
  var gender = g === 'M' ? 'Ανδρών' : (g === 'W' || g === 'F') ? 'Γυναικών' : g === 'X' ? 'Α+Γ' : '';
  return {
    event: [dist, style, gender].filter(function (x) { return x; }).join(' '),
    cat: swimHeatCategory_(t.Category_Description_ENG),
    round: swimHeatRound_(t.PhaseType_ENG, t.PhaseDescription_ENG, Number(t.UnitNum) || 0)
  };
}

/** Η κατηγορία όταν δεν είναι η γενική («Juniors»), αλλιώς ''. */
function swimHeatCategory_(cat) {
  var s = swimHeatPlain_(String(cat || '')).toUpperCase().replace(/^(MEN|WOMEN|MIXED|BOYS|GIRLS)\s*-\s*/, '').trim();
  if (!s || /GENERAL|OPEN|ABSOLUTE|ΓΕΝΙΚ|ΑΝΟΙΧΤ|ΑΝΔΡ|ΓΥΝΑΙΚ/.test(s)) return '';
  return s.charAt(0) + s.slice(1).toLowerCase();
}

/** «Σειρά 3», «Ημιτελικός 1», «Τελικός Α», ή '' (ο γύρος από τα live, όπως το Kinovea: SwimOfficialResults.Round). */
function swimHeatRound_(type, description, num) {
  var s = (String(type || '') + ' ' + String(description || '')).toUpperCase();
  var m = s.match(/FINAL\s*([A-D])\b/) || s.match(/\b([A-D])\s*FINAL/);
  var letter = m ? { A: 'Α', B: 'Β', C: 'Γ', D: 'Δ' }[m[1]] : '';
  if (s.indexOf('TIM') >= 0 || s.indexOf('SERIES') >= 0) return num ? 'Σειρά ' + num : 'Σειρές';
  if (s.indexOf('SEMI') >= 0) return 'Ημιτελικός' + (num ? ' ' + num : '');
  if (s.indexOf('PRE') >= 0 || s.indexOf('QUALIF') >= 0 || s.indexOf('HEAT') >= 0) return num ? 'Σειρά ' + num : 'Προκριματικά';
  if (s.indexOf('FIN') >= 0) return 'Τελικός' + (letter ? ' ' + letter : '');
  return num ? 'Σειρά ' + num : '';
}

function swimHeatPlain_(s) {
  return String(s || '').normalize('NFD').replace(/[̀-ͯ]/g, '');
}

function swimKoeGet_(path) {
  // Τα live απαντούν 401 χωρίς τη σελίδα από όπου έρχεται η κλήση (όπως ο φυλλομετρητής· SwimOfficialResults.RefererFor).
  var resp = UrlFetchApp.fetch(SWIM_KOE_LIVE_ + path, { muteHttpExceptions: true, headers: { Accept: 'application/json', Referer: SWIM_KOE_LIVE_ + '/' } });
  var code = resp.getResponseCode();
  if (code !== 200) throw new Error(swimT_('Τα live της ΚΟΕ δεν απάντησαν') + ' (' + code + ')');
  return JSON.parse(resp.getContentText());
}
