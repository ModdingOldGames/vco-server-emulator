namespace OpenVCO.ContentGen;

/// <summary>
/// Curated period (16th-17th century) given-name pools, one per culture, from which generic
/// service NPCs ("Docker", "Bank Clerk", "Tailor"...) get a deterministic personal name.
/// The owner may edit these lists freely. Names are ASCII only (diacritics stripped) because the
/// 0.70 client bitmap fonts have no accented glyphs. Chinese, Korean and Vietnamese entries are
/// family name + given name in native order; Japanese entries are Edo-era commoner given names.
/// </summary>
internal static class NpcNamePools
{
    public sealed record Pool(string[] Male, string[] Female);

    /// <summary>Culture of each city / place (the scene "Place" names of the game).</summary>
    public static readonly Dictionary<string, string> CityCulture = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Oslo"] = "Norwegian",
        ["Hamburg"] = "German",
        ["Reykjavik"] = "Icelandic",
        ["London"] = "English",
        ["Amsterdam"] = "Dutch",
        ["Bordeaux"] = "French",
        ["Lisbon"] = "Portuguese",
        ["Seville"] = "Spanish",
        ["Barcelona"] = "Catalan",
        ["Genoa"] = "Italian",
        ["Venice"] = "Italian",
        ["Athens"] = "Greek",
        ["Istanbul"] = "Ottoman Turkish",
        ["Beirut"] = "Arabic",
        ["Alexander"] = "Arabic",
        ["Alexandria"] = "Arabic",
        ["Tripoli"] = "Arabic",
        ["Algiers"] = "Arabic",
        ["Stockholm"] = "Swedish",
        ["Madeira"] = "Portuguese",
        ["Las Palmas"] = "Spanish",
        ["Dakar"] = "Wolof",
        ["Accra"] = "Akan-Ga",
        ["Luanda"] = "Kongo-Mbundu",
        ["Cape Town"] = "Dutch",
        ["Mozambique"] = "Swahili",
        ["Mogadishu"] = "Somali",
        ["Aden"] = "Arabic",
        ["Suez"] = "Arabic",
        ["Muscat"] = "Arabic",
        ["Basra"] = "Arabic",
        ["Bombay"] = "Indian",
        ["Sri Lanka"] = "Sinhalese",
        ["Malacca"] = "Malay",
        ["Semarang"] = "Javanese",
        ["Tourane"] = "Vietnamese",
        ["Quanzhou"] = "Chinese",
        ["Seoul"] = "Korean",
        ["Nagasaki"] = "Japanese",
        ["Edo"] = "Japanese",
        ["Zhigu"] = "Chinese",
        ["Beijing"] = "Chinese",
        ["Jejudo"] = "Korean",
        ["Ulleung"] = "Korean",
        ["Thassos"] = "Greek",
        ["Madagascar"] = "Malagasy",
        ["Corsica"] = "Italian",
        ["Crete"] = "Greek",
        ["Cyprus"] = "Greek",
        ["Lemnos"] = "Greek",
        ["Sicily"] = "Italian",
        ["Mallorca"] = "Catalan",
        ["Faial"] = "Portuguese",
        ["Santa Maria"] = "Portuguese",
        ["Tortue"] = "French",
        ["Hurricane"] = "Mixed European",
        ["Salinas"] = "Spanish",
        ["Seward"] = "Nahua",
        ["Cruz"] = "Spanish",
        ["Magellan Supply Station"] = "Spanish",
        ["San Francisco"] = "Spanish",
        ["San Diego"] = "Spanish",
        ["Colony 1"] = "Mixed European",
        ["Colony 2"] = "Mixed European",
        ["Colony 3"] = "Mixed European",
        ["Colony 4"] = "Mixed European",
        ["Prologue"] = "English",
        ["Tunis"] = "Arabic",
    };

    public static readonly Dictionary<string, Pool> Cultures = new()
    {
        ["Norwegian"] = new(
            new[]
            {
                "Arne", "Bjorn", "Erik", "Hakon", "Halvor", "Ivar", "Jon", "Knut", "Lars", "Nils", "Ole",
                "Peder", "Rasmus", "Sigurd", "Torstein", "Tore", "Trond", "Anders", "Asbjorn", "Audun",
                "Bard", "Eilif", "Einar", "Eirik", "Finn", "Gudbrand", "Gunnar", "Gisle", "Hallvard", "Helge",
                "Henrik", "Ingebrigt", "Iver", "Jakob", "Jens", "Johannes", "Kjetil", "Kristen", "Mikkel",
                "Morten", "Oluf", "Paal", "Povel", "Steinar", "Svein", "Sjur", "Tollef", "Torgeir", "Tormod",
                "Torkel", "Ulrik", "Aslak", "Amund", "Brynjolf", "Engebret", "Gaute", "Hans", "Isak",
                "Lauritz", "Torbjorn"
            },
            new[]
            {
                "Anne", "Astrid", "Berit", "Birgitte", "Gjertrud", "Gro", "Guri", "Gunhild", "Ingeborg",
                "Ingrid", "Kari", "Kirsten", "Marit", "Ragnhild", "Sigrid", "Siri", "Synnove", "Tora",
                "Margrete", "Karen", "Mette", "Dorthe", "Aase", "Helga"
            }),
        ["Icelandic"] = new(
            new[]
            {
                "Jon", "Gudmundur", "Sigurdur", "Olafur", "Bjarni", "Einar", "Magnus", "Arni", "Thorsteinn",
                "Pall", "Halldor", "Gisli", "Asgeir", "Ari", "Bardur", "Brynjolfur", "Eirikur", "Eyjolfur",
                "Finnur", "Grimur", "Gunnar", "Haflidi", "Helgi", "Hjalti", "Illugi", "Ingimundur",
                "Isleifur", "Jakob", "Ketill", "Kolbeinn", "Loftur", "Narfi", "Oddur", "Ormur", "Runolfur",
                "Saemundur", "Snorri", "Steinn", "Sveinn", "Thordur", "Thorlakur", "Thorvaldur", "Tomas",
                "Vigfus", "Thorkell", "Hannes", "Erlendur", "Teitur", "Asmundur", "Bergur", "Torfi"
            },
            new[]
            {
                "Gudrun", "Sigridur", "Ingibjorg", "Helga", "Margret", "Thorunn", "Valgerdur", "Halldora",
                "Gudny", "Ragnheidur", "Solveig", "Thordis", "Steinunn", "Kristin", "Herdis", "Asdis",
                "Ingunn", "Oddny"
            }),
        ["Swedish"] = new(
            new[]
            {
                "Anders", "Bengt", "Erik", "Goran", "Hans", "Jakob", "Johan", "Jons", "Lars", "Magnus",
                "Mats", "Nils", "Olof", "Per", "Sven", "Arvid", "Axel", "Bjorn", "Bo", "Brynolf", "Clas",
                "Didrik", "Elof", "Erland", "Folke", "Gudmund", "Hakan", "Henrik", "Ingemar", "Isak", "Joen",
                "Jesper", "Knut", "Lasse", "Mans", "Mikael", "Mauritz", "Mickel", "Olle", "Peder", "Ragvald",
                "Sten", "Sune", "Ture", "Tord", "Ulf", "Gabriel", "Jonas", "Samuel", "Simon", "Staffan",
                "Torsten"
            },
            new[]
            {
                "Anna", "Brita", "Kerstin", "Karin", "Ingrid", "Margareta", "Elin", "Ebba", "Gunilla",
                "Ingegerd", "Malin", "Marit", "Sigrid", "Agneta", "Beata", "Cecilia", "Dorotea", "Gertrud",
                "Kajsa", "Sara"
            }),
        ["German"] = new(
            new[]
            {
                "Hans", "Heinrich", "Jakob", "Johann", "Jurgen", "Klaus", "Konrad", "Kaspar", "Lorenz",
                "Matthias", "Michel", "Peter", "Ulrich", "Wolfgang", "Andreas", "Bartholomaus", "Berend",
                "Burchard", "Christoph", "Dietrich", "Detlef", "Eberhard", "Friedrich", "Georg", "Gerhard",
                "Gottfried", "Hartwig", "Hermann", "Hieronymus", "Hinrich", "Jochim", "Karsten", "Lambert",
                "Lukas", "Ludolf", "Markus", "Martin", "Melchior", "Nikolaus", "Otto", "Philipp", "Reimer",
                "Rudolf", "Sebastian", "Simon", "Steffen", "Tobias", "Valentin", "Veit", "Wendel",
                "Balthasar", "Benedikt", "Cord", "Ebert", "Godeke", "Heino", "Jasper", "Thies", "Tonnies"
            },
            new[]
            {
                "Anna", "Barbara", "Dorothea", "Gertrud", "Katharina", "Margaretha", "Magdalena", "Ursula",
                "Agnes", "Anneke", "Christina", "Gesche", "Ilsabe", "Metta", "Sophia", "Wiebke", "Adelheid",
                "Elsabe", "Trine", "Regina"
            }),
        ["English"] = new(
            new[]
            {
                "John", "Richard", "Nicholas", "Hugh", "Ralph", "Walter", "Roger", "George", "Francis",
                "Christopher", "Humphrey", "Giles", "Gilbert", "Simon", "Peter", "Stephen", "Lawrence",
                "Matthew", "Anthony", "Bartholomew", "Jasper", "Edmund", "Oliver", "Nathaniel", "Samuel",
                "Benjamin", "Tobias", "Jeremy", "Josias", "Abraham", "Isaac", "Miles", "Ambrose", "Martin",
                "Philip", "Roland", "Toby", "Ellis", "Clement", "Arthur", "Owen", "Barnaby", "Godfrey",
                "Silas", "Valentine", "Josiah", "Gabriel", "Tristram", "Adam", "Daniel", "Michael", "Andrew",
                "Luke", "Timothy", "Ezekiel", "Reynold", "Cuthbert", "Jonas"
            },
            new[]
            {
                "Anne", "Margaret", "Joan", "Alice", "Agnes", "Katherine", "Jane", "Dorothy", "Frances",
                "Susanna", "Judith", "Isabel", "Bridget", "Joyce", "Ellen", "Rose", "Margery", "Prudence",
                "Temperance", "Sarah", "Rebecca", "Martha", "Elinor", "Lettice", "Cicely", "Avis", "Barbara",
                "Amy", "Hester"
            }),
        ["Dutch"] = new(
            new[]
            {
                "Jan", "Pieter", "Claes", "Cornelis", "Dirck", "Gerrit", "Hendrick", "Jacob", "Adriaen",
                "Abraham", "Aert", "Arent", "Barent", "Bartholomeus", "Evert", "Frans", "Floris", "Gijsbert",
                "Govert", "Harmen", "Huybrecht", "Isaac", "Jacobus", "Joost", "Joris", "Lambert", "Lucas",
                "Maarten", "Michiel", "Olivier", "Reynier", "Rutger", "Sybrant", "Teunis", "Thijs",
                "Volckert", "Wouter", "Ysbrand", "Roelof", "Sander", "Steven", "Symon", "Allard", "Anthonie",
                "Baltus", "Coenraet", "Daniel", "Egbert", "Hans", "Hessel", "Jochem", "Kees", "Laurens",
                "Quirijn", "Wessel", "Abel"
            },
            new[]
            {
                "Aeltje", "Anna", "Annetje", "Catharina", "Grietje", "Geertruyd", "Hester", "Judith",
                "Lysbeth", "Machteld", "Maritje", "Neeltje", "Sara", "Tryntje", "Weyntje", "Aefje", "Baertje",
                "Cornelia", "Dieuwer", "Geesje", "Hillegond", "Jannetje"
            }),
        ["French"] = new(
            new[]
            {
                "Jean", "Pierre", "Jacques", "Nicolas", "Guillaume", "Francois", "Antoine", "Claude",
                "Etienne", "Michel", "Bernard", "Mathieu", "Simon", "Laurent", "Martin", "Arnaud", "Bertrand",
                "Denis", "Gilles", "Guy", "Hugues", "Jerome", "Joseph", "Julien", "Mathurin", "Noel",
                "Olivier", "Philippe", "Raymond", "Remy", "Sebastien", "Thibaut", "Vincent", "Yves", "Andre",
                "Barthelemy", "Blaise", "Clement", "Didier", "Florent", "Gabriel", "Gaspard", "Germain",
                "Guilhem", "Jeannot", "Leger", "Marc", "Pons", "Raoul", "Thierry", "Benoit", "Bastien",
                "Gervais", "Hilaire", "Lucas", "Urbain"
            },
            new[]
            {
                "Jeanne", "Marguerite", "Catherine", "Anne", "Francoise", "Louise", "Madeleine", "Isabeau",
                "Perrine", "Claudine", "Antoinette", "Jacqueline", "Guillemette", "Marthe", "Suzanne",
                "Genevieve", "Agnes", "Toinette", "Nicole", "Barbe", "Collette", "Denise"
            }),
        ["Portuguese"] = new(
            new[]
            {
                "Joao", "Pedro", "Manuel", "Francisco", "Diogo", "Duarte", "Goncalo", "Fernao", "Afonso",
                "Alvaro", "Bartolomeu", "Bento", "Bras", "Cristovao", "Domingos", "Estevao", "Gaspar", "Gil",
                "Jeronimo", "Jorge", "Lopo", "Lourenco", "Luis", "Martim", "Mateus", "Miguel", "Nuno",
                "Rodrigo", "Rui", "Salvador", "Sebastiao", "Simao", "Tome", "Aires", "Amaro", "Andre",
                "Baltasar", "Belchior", "Cosme", "Damiao", "Fradique", "Heitor", "Henrique", "Inacio",
                "Jacome", "Leonel", "Marcos", "Mendo", "Nicolau", "Rafael", "Sancho", "Tristao", "Vicente",
                "Adao"
            },
            new[]
            {
                "Ana", "Beatriz", "Catarina", "Isabel", "Joana", "Leonor", "Margarida", "Briolanja", "Brites",
                "Filipa", "Ines", "Guiomar", "Violante", "Mecia", "Francisca", "Antonia", "Luisa", "Branca",
                "Clara"
            }),
        ["Spanish"] = new(
            new[]
            {
                "Juan", "Pedro", "Diego", "Francisco", "Alonso", "Hernando", "Gonzalo", "Rodrigo", "Fernando",
                "Andres", "Bartolome", "Baltasar", "Benito", "Blas", "Cristobal", "Domingo", "Esteban",
                "Felipe", "Gaspar", "Gil", "Gregorio", "Ignacio", "Jeronimo", "Jorge", "Jose", "Lope",
                "Lorenzo", "Lucas", "Luis", "Manuel", "Marcos", "Martin", "Mateo", "Melchor", "Miguel",
                "Nicolas", "Pablo", "Rafael", "Ramon", "Sancho", "Sebastian", "Simon", "Tomas", "Vicente",
                "Agustin", "Bernardino", "Cosme", "Damian", "Fabian", "Gines", "Hernan", "Inigo", "Leandro",
                "Pascual", "Toribio", "Ambrosio"
            },
            new[]
            {
                "Ana", "Catalina", "Isabel", "Juana", "Leonor", "Beatriz", "Francisca", "Ines", "Lucia",
                "Mencia", "Teresa", "Elvira", "Constanza", "Ursula", "Magdalena", "Luisa", "Antonia",
                "Barbola", "Quiteria", "Mariana", "Jeronima"
            }),
        ["Catalan"] = new(
            new[]
            {
                "Joan", "Pere", "Jaume", "Francesc", "Antoni", "Bernat", "Miquel", "Jordi", "Bartomeu",
                "Gabriel", "Guillem", "Lluis", "Marti", "Mateu", "Nicolau", "Onofre", "Rafel", "Salvador",
                "Sebastia", "Tomas", "Andreu", "Arnau", "Benet", "Berenguer", "Bonaventura", "Cristofol",
                "Damia", "Esteve", "Feliu", "Galceran", "Gaspar", "Jeroni", "Josep", "Llorenc", "Macia",
                "Narcis", "Pons", "Ramon", "Simo", "Valenti", "Vicenc", "Agusti", "Baltasar", "Climent",
                "Dalmau", "Ferran", "Isidre", "Magi", "Pasqual", "Blai"
            },
            new[]
            {
                "Anna", "Caterina", "Elisabet", "Eulalia", "Francesca", "Joana", "Margarida", "Montserrat",
                "Marianna", "Isabel", "Antonia", "Agnes", "Elionor", "Esperanca", "Magdalena", "Paula",
                "Rafaela", "Violant"
            }),
        ["Italian"] = new(
            new[]
            {
                "Giovanni", "Pietro", "Francesco", "Marco", "Andrea", "Bernardo", "Domenico", "Giacomo",
                "Girolamo", "Lorenzo", "Luca", "Matteo", "Michele", "Niccolo", "Simone", "Stefano", "Tommaso",
                "Vincenzo", "Agostino", "Alvise", "Battista", "Bartolomeo", "Benedetto", "Cristoforo",
                "Zuane", "Zorzi", "Bastiano", "Biagio", "Carlo", "Cesare", "Donato", "Ercole", "Fabrizio",
                "Filippo", "Gasparo", "Giuliano", "Gregorio", "Ippolito", "Iacopo", "Lodovico", "Ottavio",
                "Pasquale", "Raffaele", "Sebastiano", "Taddeo", "Tiberio", "Ugo", "Valerio", "Baccio",
                "Giorgio", "Ambrogio", "Prospero"
            },
            new[]
            {
                "Caterina", "Lucrezia", "Isabetta", "Maddalena", "Margherita", "Laura", "Lucia", "Chiara",
                "Giovanna", "Francesca", "Bianca", "Cassandra", "Cecilia", "Diana", "Ginevra", "Livia",
                "Marietta", "Orsola", "Paola", "Veronica", "Vittoria", "Zanetta"
            }),
        ["Greek"] = new(
            new[]
            {
                "Georgios", "Ioannis", "Nikolaos", "Dimitrios", "Konstantinos", "Michail", "Manolis",
                "Stamatis", "Andreas", "Athanasios", "Christodoulos", "Emmanouil", "Evangelos", "Gerasimos",
                "Ilias", "Kostas", "Lambros", "Markos", "Matthaios", "Nikitas", "Panagiotis", "Petros",
                "Sotiris", "Spyridon", "Stavros", "Theodoros", "Vasilios", "Zacharias", "Angelos",
                "Anastasios", "Charalambos", "Diamantis", "Fotios", "Grigorios", "Iakovos", "Kyriakos",
                "Loukas", "Mitros", "Nektarios", "Pantelis", "Prokopios", "Simeon", "Stefanos", "Tryfon",
                "Zisis", "Alexios", "Damianos", "Efstathios", "Iosif", "Kosmas", "Mavroudis", "Nikiforos",
                "Stylianos"
            },
            new[]
            {
                "Anna", "Aikaterini", "Sofia", "Irini", "Theodora", "Kyriaki", "Despina", "Zoi", "Marina",
                "Anastasia", "Chrysoula", "Smaragda", "Panagiota", "Evdokia", "Stamatia", "Paraskevi",
                "Argyro", "Kalliopi"
            }),
        ["Ottoman Turkish"] = new(
            new[]
            {
                "Mehmed", "Ahmed", "Mustafa", "Osman", "Ibrahim", "Yusuf", "Hamza", "Halil", "Ismail",
                "Kasim", "Musa", "Omer", "Ramazan", "Recep", "Bayram", "Bekir", "Cafer", "Davud", "Emin",
                "Ferhad", "Iskender", "Mansur", "Nasuh", "Nuh", "Resul", "Tahir", "Veli", "Yakub", "Yunus",
                "Zekeriya", "Abdi", "Ayas", "Balaban", "Behram", "Bali", "Dervis", "Durmus", "Ebubekir",
                "Eyub", "Hayder", "Ilyas", "Isa", "Memi", "Nebi", "Salih", "Seydi", "Sevindik", "Umur",
                "Yahya", "Zeynel", "Ayaz", "Cuneyd", "Hudaverdi", "Satilmis"
            },
            new[]
            {
                "Ayse", "Fatma", "Hatice", "Emine", "Zeynep", "Rabia", "Saliha", "Gulbahar", "Kamer",
                "Hanife", "Esma", "Huma", "Sitti", "Nefise", "Rukiye", "Aynisah", "Gulsah", "Selime", "Havva",
                "Dilsad"
            }),
        ["Arabic"] = new(
            new[]
            {
                "Ahmad", "Muhammad", "Umar", "Yusuf", "Ibrahim", "Khalil", "Mustafa", "Salih", "Said",
                "Sulayman", "Musa", "Isa", "Yahya", "Yunus", "Ismail", "Abbas", "Ayyub", "Bakr", "Bilal",
                "Badr", "Fadl", "Faraj", "Hamid", "Hamza", "Harun", "Idris", "Jabir", "Jafar", "Jamal",
                "Khalid", "Mansur", "Marzuq", "Masud", "Nasir", "Qasim", "Rashid", "Ridwan", "Saad", "Salim",
                "Shakir", "Sharif", "Tahir", "Uthman", "Walid", "Yaqub", "Zayd", "Zakariya", "Ammar",
                "Darwish", "Ghalib", "Habib", "Hilal", "Ilyas", "Jawad", "Karim", "Latif", "Mubarak", "Munir",
                "Nabil", "Raslan", "Sabir", "Sadiq", "Shihab", "Ziyad", "Bashir"
            },
            new[]
            {
                "Fatima", "Aisha", "Khadija", "Zaynab", "Amina", "Halima", "Ruqayya", "Safiyya", "Sakina",
                "Salma", "Zahra", "Nafisa", "Layla", "Asma", "Hafsa", "Sumayya", "Rabia", "Shams", "Badra",
                "Jamila", "Latifa", "Yasmin", "Hind"
            }),
        ["Wolof"] = new(
            new[]
            {
                "Samba", "Demba", "Massamba", "Biram", "Ndiaga", "Amadou", "Mamadou", "Modou", "Moussa",
                "Ousmane", "Alioune", "Babacar", "Cheikh", "Djibril", "Doudou", "Ibrahima", "Lamine",
                "Malick", "Mansour", "Matar", "Momar", "Saliou", "Souleymane", "Yoro", "Gora", "Ngor", "Sidy",
                "Mor", "Assane", "Madior", "Massar", "Fallou", "Daouda", "Pathe", "Bocar", "Bara", "Dethie",
                "Meissa", "Bouna", "Talla"
            },
            new[]
            {
                "Fatou", "Awa", "Coumba", "Khady", "Aminata", "Mariama", "Rokhaya", "Ndeye", "Astou",
                "Yacine", "Dieynaba", "Penda", "Kine", "Ndella", "Seynabou", "Binta", "Oumy"
            }),
        ["Akan-Ga"] = new(
            new[]
            {
                "Kwasi", "Kwadwo", "Kwabena", "Kwaku", "Yaw", "Kofi", "Kwame", "Kobina", "Kweku", "Ekow",
                "Kojo", "Kwesi", "Kwamina", "Ebo", "Fiifi", "Manu", "Mensah", "Badu", "Duku", "Ata", "Tetteh",
                "Lartey", "Ashitey", "Quaye", "Okai", "Odoi", "Kpakpo", "Adjei", "Ayitey", "Amartey",
                "Laryea", "Ankrah", "Kotey", "Okine", "Ashong", "Darku"
            },
            new[]
            {
                "Akosua", "Adwoa", "Abena", "Akua", "Yaa", "Afua", "Ama", "Esi", "Efua", "Araba", "Ekua",
                "Aba", "Dedei", "Akweley", "Korkor"
            }),
        ["Kongo-Mbundu"] = new(
            new[]
            {
                "Nsaku", "Nkanga", "Mpanzu", "Nsimba", "Nzuzi", "Mabiala", "Matondo", "Nlandu", "Ngoma",
                "Kiala", "Mavungu", "Tati", "Kinkela", "Nkembo", "Lusala", "Makiadi", "Mbuta", "Nlemvo",
                "Ndongala", "Domingos", "Francisco", "Manuel", "Pedro", "Garcia", "Sebastiao", "Bento",
                "Ambrosio", "Lourenco", "Cristovao", "Simao", "Gaspar", "Matias"
            },
            new[]
            {
                "Nkenge", "Nsona", "Luzolo", "Nzola", "Ana", "Isabel", "Catarina", "Luzia", "Joana", "Brites",
                "Graca", "Leonor", "Ines"
            }),
        ["Swahili"] = new(
            new[]
            {
                "Bakari", "Juma", "Athumani", "Hamisi", "Salimu", "Shabani", "Ramadhani", "Mwinyi", "Omari",
                "Rashidi", "Saidi", "Mussa", "Issa", "Yusufu", "Ibrahimu", "Hamadi", "Mbaraka", "Faki",
                "Kombo", "Makame", "Shaibu", "Selemani", "Sefu", "Zuberi", "Kassimu", "Shamte", "Abeid",
                "Nassoro", "Machano", "Ameri", "Kheri", "Mataka", "Sudi", "Uledi", "Mbwana", "Jabiri",
                "Daudi"
            },
            new[]
            {
                "Mwanaisha", "Mwajuma", "Mwanahawa", "Fatuma", "Zainabu", "Asha", "Mwanaidi", "Mwatima",
                "Rehema", "Mwanakombo", "Halima", "Saumu", "Amina", "Tatu", "Pili", "Mosi"
            }),
        ["Somali"] = new(
            new[]
            {
                "Abdi", "Farah", "Warsame", "Jama", "Nur", "Guled", "Hirsi", "Yusuf", "Ahmed", "Osman",
                "Mohamed", "Ismail", "Omar", "Duale", "Elmi", "Egal", "Gedi", "Mahad", "Muse", "Roble",
                "Samatar", "Shire", "Warfa", "Yasin", "Abshir", "Dirie", "Isse", "Kahin", "Magan", "Mursal",
                "Odowa", "Sahal", "Shirwa", "Waberi", "Liban", "Awale", "Dahir"
            },
            new[]
            {
                "Halimo", "Fadumo", "Asha", "Hawa", "Khadijo", "Sahra", "Ubah", "Ayan", "Hodan", "Shamso",
                "Idil", "Ruqiya", "Ladan", "Deeqa", "Ifrah"
            }),
        ["Malagasy"] = new(
            new[]
            {
                "Rakoto", "Rabe", "Ralay", "Rabary", "Rakotobe", "Razafy", "Rafidy", "Ramaro", "Ranaivo",
                "Rasolo", "Ravelo", "Ratsimba", "Ramanana", "Rakotomalala", "Rafaralahy", "Ralaivao",
                "Ratsara", "Rakotonirina", "Ramahery", "Ratovo", "Rakotozafy", "Ratsimandresy",
                "Razafindrabe", "Ravoninahitra", "Rakotondrabe", "Rajaona", "Ramiaramanana", "Rabenoro",
                "Ramarolahy", "Rakotovao", "Rajaonarivelo"
            },
            new[]
            {
                "Rasoa", "Rasoanaivo", "Rasoamanana", "Ravao", "Rasoahery", "Rafaramalala", "Ravololona",
                "Raketaka", "Rasoavelo", "Ramalala", "Ranivo", "Rasoanirina", "Raharimalala", "Razanadrasoa"
            }),
        ["Indian"] = new(
            new[]
            {
                "Ramaji", "Vithoji", "Malhar", "Govind", "Hari", "Keshav", "Krishnaji", "Laxman", "Madhav",
                "Narayan", "Pandurang", "Raghunath", "Sakharam", "Trimbak", "Vishnu", "Yashwant", "Baji",
                "Bhikaji", "Janardan", "Mahipat", "Moro", "Naro", "Raoji", "Vasudev", "Ganoji", "Hiroji",
                "Kondaji", "Bhimji", "Jivan", "Kalyan", "Lalji", "Mavji", "Nathu", "Premji", "Ratanji",
                "Somji", "Devji", "Karsan", "Gokuldas", "Haridas", "Jethabhai", "Rama", "Gopal", "Damodar",
                "Mukund", "Sadashiv", "Vaman", "Ganesh", "Shankar", "Mahadev"
            },
            new[]
            {
                "Radha", "Sita", "Lakshmi", "Parvati", "Yamuna", "Godavari", "Saraswati", "Gangabai",
                "Anandi", "Kashibai", "Rukmini", "Savitri", "Tara", "Sakhu", "Bhagirathi", "Durga", "Kamala",
                "Janaki", "Mangala"
            }),
        ["Sinhalese"] = new(
            new[]
            {
                "Kiri Banda", "Ukku Banda", "Tikiri Banda", "Punchi Banda", "Heen Banda", "Loku Banda",
                "Dingiri Banda", "Ran Banda", "Kalu Banda", "Kiri Appu", "Ukku Appu", "Podi Appu",
                "Loku Appu", "Heen Appu", "Kalu Appu", "Kirihami", "Ranhami", "Punchihami", "Mudalihami",
                "Appuhami", "Ukku Rala", "Kiri Rala", "Tikiri Rala", "Punchi Rala", "Dingiri Rala", "Babun",
                "Singho", "Podi Singho", "Sinno", "Rankiri"
            },
            new[]
            {
                "Kiri Menika", "Ukku Menika", "Tikiri Menika", "Punchi Menika", "Dingiri Menika",
                "Heen Menika", "Ran Menika", "Loku Menika", "Kalu Hamine", "Podi Hamine", "Podi Nona",
                "Baba Nona", "Loku Nona"
            }),
        ["Malay"] = new(
            new[]
            {
                "Ahmad", "Daud", "Hamzah", "Ibrahim", "Ismail", "Kassim", "Musa", "Omar", "Osman", "Salleh",
                "Sulaiman", "Yaakub", "Yusof", "Zainal", "Awang", "Bujang", "Dollah", "Embong", "Jusoh",
                "Mat", "Ngah", "Alang", "Andak", "Busu", "Sulong", "Kulup", "Kechik", "Mamat", "Yahya",
                "Idris", "Jaafar", "Hashim", "Ishak", "Latif", "Mansur", "Tahir", "Ujang", "Bakar", "Deraman",
                "Hamid", "Said", "Selamat", "Taib", "Hitam"
            },
            new[]
            {
                "Aminah", "Fatimah", "Siti", "Mah", "Esah", "Halimah", "Khatijah", "Zainab", "Salmah", "Hawa",
                "Mek", "Puteh", "Tijah", "Som", "Senah", "Bedah", "Kalsom"
            }),
        ["Javanese"] = new(
            new[]
            {
                "Jaya", "Wira", "Sura", "Kerta", "Wangsa", "Dipa", "Naya", "Suta", "Prana", "Sastra",
                "Jayawangsa", "Wiradana", "Suradipa", "Wangsadipa", "Kartadipa", "Setrawijaya", "Natawangsa",
                "Surajaya", "Wirasana", "Jayaprana", "Kartawangsa", "Martawijaya", "Dipanaya", "Wangsajaya",
                "Sutadipa", "Wirapraja", "Jayasupanta", "Mangunjaya", "Sastrawijaya", "Prawirasuta",
                "Nayawangsa", "Suranata", "Kertanaya"
            },
            new[]
            {
                "Sri", "Ratna", "Sekar", "Melati", "Wulan", "Sari", "Arum", "Endang", "Lasmi", "Kenanga",
                "Dewi", "Rasmi", "Sukesi", "Larasati"
            }),
        ["Vietnamese"] = new(
            new[]
            {
                "Nguyen Van Thien", "Tran Van Phuc", "Le Van Tai", "Pham Van Loc", "Hoang Van Duc",
                "Huynh Van Tho", "Phan Van Hoa", "Vo Van Khanh", "Dang Van Sang", "Bui Van Tuan",
                "Do Van Hieu", "Ngo Van Tam", "Duong Van Long", "Ly Van Hai", "Nguyen Huu Tri",
                "Tran Huu Nghia", "Le Huu Phuoc", "Pham Cong Binh", "Nguyen Duc Lam", "Tran Duc Hien",
                "Le Quang Vinh", "Hoang Quang Dinh", "Huynh Ngoc Son", "Vo Huu Loi", "Dang Cong Tin",
                "Bui Huu Nhan", "Do Quang Thinh", "Ngo Duc Toan", "Duong Cong Khiem", "Ly Huu Thien",
                "Nguyen Van Kiet", "Tran Van Dat", "Le Van Hung", "Phan Huu Luong"
            },
            new[]
            {
                "Nguyen Thi Lan", "Tran Thi Hoa", "Le Thi Mai", "Pham Thi Hong", "Hoang Thi Cuc",
                "Huynh Thi Dao", "Phan Thi Hanh", "Vo Thi Lieu", "Dang Thi Thu", "Bui Thi Nga", "Do Thi Tam",
                "Ngo Thi Xuan", "Duong Thi Huong"
            }),
        ["Chinese"] = new(
            new[]
            {
                "Lin Shide", "Chen Wenhua", "Huang Zhiyuan", "Wang Dezhong", "Li Guocai", "Zhang Yongfu",
                "Liu Shirong", "Wu Tianci", "Xu Bangyan", "Cai Jinshui", "Hong Dexing", "Su Yuanchang",
                "Guo Shilin", "Zhou Wenbing", "Yang Ruchun", "Zhao Jinglong", "Sun Youcai", "He Qingyun",
                "Lu Zhenbang", "Fang Weiyi", "Xie Tianyou", "Ye Chengzhi", "Shi Yongxiang", "Jiang Rubiao",
                "Tang Shengzu", "Qiu Dahai", "Pan Yuchang", "Luo Baocheng", "Liang Shiwen", "Deng Guoxiang",
                "Yan Jinyuan", "Zeng Wanfu", "Peng Zhide", "Cao Dexian", "Han Yongan", "Feng Shixiong",
                "Du Mingxuan", "Shen Jiayou", "Tian Fuyuan", "Wei Chengen", "Xiao Rufeng", "Ding Shiying",
                "Yu Wenbao", "Lai Defu", "Hu Dakun", "Lu Jinfa", "Chen Yongtai", "Lin Wanshun",
                "Huang Fuquan", "Gao Tingyu"
            },
            new[]
            {
                "Lin Yuniang", "Chen Qiaoniang", "Huang Meiying", "Wang Shuzhen", "Li Xiulan",
                "Zhang Cuiying", "Liu Yulan", "Wu Suzhen", "Cai Ruilian", "Su Huiniang", "Guo Yuezhen",
                "Zhou Fengxian", "Yang Baozhu", "Zhao Lanying", "Hong Suniang", "He Cuilan", "Ye Qiuxiang",
                "Pan Yufeng"
            }),
        ["Korean"] = new(
            new[]
            {
                "Kim Deoksu", "Yi Manseok", "Bak Seongho", "Choe Gilsu", "Jeong Daegeun", "Gang Bokdong",
                "Jo Yongho", "Yun Chilseong", "Jang Manbok", "Seo Gwiseong", "Sin Dolsoe", "Gwon Eokman",
                "Hwang Bongnam", "Song Bokman", "Yu Sangbong", "Mun Deokpal", "Baek Sundol", "Heo Chilbok",
                "Nam Gyeongsu", "Ha Mangeun", "Gu Yongdeok", "Min Seokdu", "Cha Bonggil", "Yang Dongsu",
                "Ji Manchun", "Pyo Deokjin", "Kim Seongdol", "Yi Chuncheol", "Bak Ilseong", "Choe Mangeum",
                "Jeong Bokseong", "Gang Deokjae", "Jo Gapsul", "Yun Bongsu", "Jang Deokpal", "Gwon Sundal",
                "Hwang Chilsu", "Song Gilbok", "Yu Seokman", "An Deokbo", "Kim Bokdol", "Yi Gapdong",
                "Bak Deokho", "Choe Yongseok", "Nam Bonggi", "Seo Manchul", "Sin Gwidong"
            },
            new[]
            {
                "Kim Bokdan", "Yi Sundeok", "Bak Kkotnim", "Choe Bunnyeo", "Jeong Geumsun", "Yun Okbun",
                "Jang Malsun", "Gang Ongnyeo", "Seo Sunnyeo", "Han Gwideok", "Hwang Deokhui", "Song Yeonhwa",
                "Jo Bokhui", "Gwon Suni", "Yi Geumdan", "Bak Malnyeo"
            }),
        ["Japanese"] = new(
            new[]
            {
                "Jinbei", "Kichibei", "Tahei", "Gonbei", "Rokubei", "Yohei", "Kyubei", "Chobei", "Jirobei",
                "Sakubei", "Shichibei", "Kihei", "Gorobei", "Mohei", "Genbei", "Ichibei", "Kyuemon",
                "Tazaemon", "Sakuemon", "Tasuke", "Kisuke", "Kyusuke", "Heisuke", "Jinsuke", "Gensuke",
                "Sanzo", "Rokuzo", "Kyuzo", "Genzo", "Shinzo", "Jiro", "Taro", "Saburo", "Shiro", "Goro",
                "Matakichi", "Seikichi", "Mokichi", "Denzaemon", "Ihei", "Kahei", "Shinbei", "Zenbei",
                "Hachibei", "Chuemon", "Yasubei", "Riemon"
            },
            new[]
            {
                "Osen", "Otsuru", "Oume", "Ohana", "Ofuku", "Otake", "Omatsu", "Otama", "Ogin", "Oyoshi",
                "Osono", "Okane", "Otsuya", "Omitsu", "Osayo", "Ochiyo", "Orin", "Osuzu"
            }),
        ["Mixed European"] = new(
            new[]
            {
                "Richard", "Jan", "Pierre", "Juan", "Nicholas", "Hendrick", "Jacques", "Alonso", "Samuel",
                "Cornelis", "Etienne", "Pedro", "Hugh", "Dirck", "Michel", "Francisco", "Roger", "Gerrit",
                "Guillaume", "Mateo", "Simon", "Joost", "Gilles", "Esteban", "Isaac", "Claes", "Mathurin",
                "Gaspar", "Ralph", "Evert", "Remy", "Lorenzo", "Josias", "Teunis", "Bastien", "Andres",
                "Walter", "Wouter", "Laurent", "Cristobal", "Abraham", "Harmen", "Yves", "Lope", "Tobias",
                "Barent", "Noel", "Benito"
            },
            new[]
            {
                "Anne", "Grietje", "Jeanne", "Catalina", "Margery", "Neeltje", "Marguerite", "Ines",
                "Susanna", "Annetje", "Perrine", "Juana", "Judith", "Tryntje", "Francoise", "Lucia"
            }),
        ["Nahua"] = new(
            new[]
            {
                "Tochtli", "Cuauhtli", "Ocelotl", "Mazatl", "Coatl", "Acatl", "Tecpatl", "Mixtli", "Ehecatl",
                "Ozomatli", "Cipactli", "Itzcuintli", "Quiahuitl", "Ollin", "Yaotl", "Tototl", "Chimalli",
                "Mitl", "Cuetlachtli", "Huitzilin", "Tochtzin", "Cuauhtzin", "Ocelotzin", "Coatzin",
                "Mazatzin", "Acatzin", "Yaotzin", "Chimaltzin", "Tlacotzin", "Ocuilin", "Cuixtli", "Zolin"
            },
            new[]
            {
                "Xochitl", "Citlali", "Necahual", "Tlaco", "Teicu", "Xoco", "Centehua", "Miahuatl",
                "Papalotl", "Atzin", "Xochitzin", "Citlaltzin"
            }),
    };
}
