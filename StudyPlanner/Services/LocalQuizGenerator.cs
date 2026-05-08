using System;
using System.Collections.Generic;
using System.Linq;

namespace StudyPlanner.Services
{
    /// <summary>
    /// Offline MCQ fallback — no fill-in-the-blank, ever.
    /// Selects a domain-specific question bank based on topic keywords.
    /// </summary>
    public static class LocalQuizGenerator
    {
        public static List<GeneratedQuestion> Generate(string title, string content, int count = 7)
        {
            var rng   = new Random(Math.Abs(title.GetHashCode()));
            var lower = (title + " " + (content ?? "")).ToLowerInvariant();
            var pool  = SelectPool(lower, title);
            return pool.OrderBy(_ => rng.Next()).Take(count).ToList();
        }

        // ── Domain selection ──────────────────────────────────────────────────

        private static List<GeneratedQuestion> SelectPool(string lower, string title)
        {
            if (lower.Contains("database") || lower.Contains("sql") ||
                lower.Contains("normalisation") || lower.Contains("normalization") ||
                lower.Contains("dbms") || lower.Contains("relational") || lower.Contains("entity"))
                return DatabasePool();

            if (lower.Contains("network") || lower.Contains("topology") ||
                lower.Contains("protocol") || lower.Contains("router") ||
                lower.Contains("lan") || lower.Contains("wan") || lower.Contains("tcp"))
                return NetworkPool();

            if (lower.Contains("cost benefit") || lower.Contains("cost-benefit") ||
                lower.Contains("payback") || lower.Contains("roi") ||
                lower.Contains("financial analysis") || lower.Contains("investment appraisal") ||
                lower.Contains("net benefit"))
                return FinancePool();

            if (lower.Contains("security") || lower.Contains("encryption") ||
                lower.Contains("firewall") || lower.Contains("malware") ||
                lower.Contains("cyber") || lower.Contains("threat") || lower.Contains("phishing"))
                return SecurityPool();

            if (lower.Contains("programming") || lower.Contains("python") ||
                lower.Contains("java") || lower.Contains("algorithm") ||
                lower.Contains("pseudocode") || lower.Contains("oop") ||
                lower.Contains("inheritance") || lower.Contains("class ") || lower.Contains("object-orient"))
                return ProgrammingPool();

            if (lower.Contains("sdlc") || lower.Contains("requirements") ||
                lower.Contains("feasibility") || lower.Contains("agile") ||
                lower.Contains("waterfall") || lower.Contains("scrum") ||
                (lower.Contains("system") && lower.Contains("analysis")))
                return SystemsPool();

            if (lower.Contains("project") || lower.Contains("stakeholder") ||
                lower.Contains("gantt") || lower.Contains("milestone") ||
                lower.Contains("risk") || lower.Contains("scope"))
                return ProjectPool();

            if (lower.Contains("web") || lower.Contains("html") ||
                lower.Contains("css") || lower.Contains("javascript") || lower.Contains("http"))
                return WebPool();

            return GenericPool(title);
        }

        // ── Database / SQL ────────────────────────────────────────────────────

        private static List<GeneratedQuestion> DatabasePool() => new()
        {
            Q("A retail company stores customer name, address, and every order detail in a single flat table, repeating the customer address on every order row. Which problem does this create?",
              "SQL queries become impossible to write",
              "Update anomalies — changing one address requires updating many rows with no guarantee of consistency",
              "The primary key becomes invalid",
              "Foreign keys cannot be created in a single-table design",
              "B", "Storing repeated data in one table causes update anomalies: if a customer moves, every order row must be updated individually — missing even one creates inconsistent data. Normalisation resolves this."),

            Q("A university database query that searches for a student by their ID is running slowly as the student table grows to 500,000 rows. What is the most effective first step?",
              "Delete old student records to shrink the table",
              "Rewrite the query using a stored procedure",
              "Add an index on the student ID column",
              "Move the database to a more powerful server",
              "C", "An index on the search column allows the database engine to find matching rows directly without scanning the whole table, dramatically reducing query time on large datasets."),

            Q("A developer creates two tables: Customer (CustomerID, Name) and Order (OrderID, CustomerID, Amount). The CustomerID in the Order table references Customer.CustomerID. What is the CustomerID in the Order table called?",
              "Primary key",
              "Candidate key",
              "Foreign key",
              "Composite key",
              "C", "A foreign key in one table references the primary key of another, establishing a relationship and enforcing referential integrity — preventing orphaned records."),

            Q("A database designer splits the Customer table into Customer (CustomerID, Name) and CustomerAddress (CustomerID, Street, City, Postcode). What normalisation benefit does this achieve?",
              "It reduces the number of SQL queries needed",
              "It allows an address to be updated in one place without affecting other records",
              "It automatically backs up address data",
              "It encrypts address data for security",
              "B", "Separating address data into its own table means an address change requires only one update, eliminating update anomalies and maintaining data consistency across all related records."),

            Q("A student needs to find all orders placed by customers who live in London. Which SQL clause filters the results to matching rows?",
              "GROUP BY",
              "ORDER BY",
              "WHERE",
              "HAVING",
              "C", "The WHERE clause filters individual rows based on a condition before any grouping occurs, making it the correct choice for filtering rows by a column value such as city."),

            Q("A database contains an Employee table and a Department table. Each employee belongs to exactly one department, and each department has many employees. Which relationship type is this?",
              "Many-to-many between Employee and Department",
              "One-to-one between Employee and Department",
              "One-to-many from Department to Employee",
              "Many-to-one from Employee to Department, which is the same as one-to-many from Department to Employee",
              "D", "A department can have many employees, but each employee belongs to one department — this one-to-many (from Department) / many-to-one (from Employee) relationship is established using a foreign key."),

            Q("A database in Second Normal Form (2NF) still has a column 'DepartmentLocation' that depends on 'DepartmentName', not on the primary key. Which normal form does this violate?",
              "First Normal Form (1NF) — repeating groups",
              "Second Normal Form (2NF) — partial dependency",
              "Third Normal Form (3NF) — transitive dependency",
              "There is no violation; this is acceptable in any normal form",
              "C", "3NF requires non-key attributes to depend only on the primary key. DepartmentLocation depending on DepartmentName (a non-key attribute) is a transitive dependency — resolved by moving it to a Department table."),

            Q("A company wants to store which students are enrolled in which modules, where each student can take many modules and each module can have many students. Which database structure is required?",
              "A single flat table with all data in one place",
              "A one-to-many relationship using a foreign key",
              "A many-to-many relationship implemented with a junction (link) table",
              "A one-to-one relationship between Student and Module",
              "C", "Many-to-many relationships cannot be directly represented with just two tables — a junction table (e.g., Enrolment) with foreign keys to both Student and Module is required.")
        };

        // ── Networks ──────────────────────────────────────────────────────────

        private static List<GeneratedQuestion> NetworkPool() => new()
        {
            Q("A small office has 20 computers all connected to a central switch. If the switch fails, all computers lose connectivity. Which network topology does this describe?",
              "Bus topology",
              "Ring topology",
              "Star topology",
              "Mesh topology",
              "C", "In a star topology all devices connect to a central switch or hub. That central device is a single point of failure — if it goes down, all connected devices lose network access."),

            Q("A web browser sends a request to a web server and receives an HTML page back. Which protocol governs this communication?",
              "FTP (File Transfer Protocol)",
              "SMTP (Simple Mail Transfer Protocol)",
              "HTTP/HTTPS (Hypertext Transfer Protocol)",
              "DNS (Domain Name System)",
              "C", "HTTP (and its secure version HTTPS) is the application-layer protocol used for transferring web pages between a client browser and a web server."),

            Q("A company wants to connect its offices in two cities over the public internet securely, so they can share internal resources as if on the same private network. Which solution is most appropriate?",
              "Increase the bandwidth of both offices",
              "Set up a Virtual Private Network (VPN)",
              "Install additional switches at both sites",
              "Switch both offices to a bus topology",
              "B", "A VPN creates an encrypted tunnel over the public internet, allowing geographically separate offices to communicate securely as though connected on the same private network."),

            Q("A network engineer notices that data packets are taking an unusually long time to travel between two routers even though the link bandwidth is not overloaded. What is this delay called?",
              "Bandwidth",
              "Throughput",
              "Latency",
              "Jitter",
              "C", "Latency is the time delay for a packet to travel from source to destination. High latency causes slow response times even when the available bandwidth is sufficient."),

            Q("An IT technician needs to assign permanent, hardware-level identifiers to all devices on a local network for communication at the data link layer. Which type of address is used?",
              "IP address",
              "MAC address",
              "Port number",
              "Subnet mask",
              "B", "A MAC (Media Access Control) address is a hardware identifier burned into a network interface card, used for communication within the same local network segment at the data link layer."),

            Q("A company's network is divided into several smaller sub-networks to reduce broadcast traffic and improve security. What technique achieves this?",
              "Network bridging",
              "Subnetting",
              "Packet switching",
              "DNS forwarding",
              "B", "Subnetting divides a larger IP network into smaller, logically separated sub-networks using subnet masks, reducing broadcast domains and improving both performance and security."),

            Q("A user types a website name into a browser and the browser retrieves the site automatically. Which service translates the human-readable domain name into an IP address?",
              "DHCP (Dynamic Host Configuration Protocol)",
              "FTP (File Transfer Protocol)",
              "DNS (Domain Name System)",
              "ARP (Address Resolution Protocol)",
              "C", "DNS resolves human-readable domain names (e.g., www.example.com) into the numerical IP addresses that routers use to route network traffic."),

            Q("A network manager wants to connect many offices across multiple cities with guaranteed performance on each link. Which network type is most appropriate?",
              "LAN (Local Area Network)",
              "PAN (Personal Area Network)",
              "WAN (Wide Area Network)",
              "VLAN (Virtual LAN)",
              "C", "A WAN (Wide Area Network) spans large geographic distances and is used to connect offices, data centres, or sites in different cities or countries — the internet itself is the largest WAN.")
        };

        // ── Finance / Cost-Benefit ────────────────────────────────────────────

        private static List<GeneratedQuestion> FinancePool() => new()
        {
            Q("A business spends £50,000 on a new system and expects to save £20,000 per year in operational costs. Using the payback period method, when does the investment break even?",
              "After 1 year",
              "After 2.5 years",
              "After 4 years",
              "After 5 years",
              "B", "Payback period = Initial investment ÷ Annual savings = £50,000 ÷ £20,000 = 2.5 years — this is the point at which cumulative savings equal the original investment."),

            Q("A cost-benefit analysis shows total benefits of £80,000 and total costs of £60,000 over 3 years. What does this result indicate?",
              "The project is not financially viable",
              "The project breaks even with no net gain",
              "The project produces a net benefit of £20,000 and is financially justified",
              "The project produces a net loss of £20,000",
              "C", "Net benefit = Total Benefits − Total Costs = £80,000 − £60,000 = £20,000. A positive net benefit means the project returns more value than it costs."),

            Q("A cost-benefit analysis identifies 'staff retraining costs' and 'software licensing fees'. Which category do these fall into?",
              "Tangible benefits",
              "Intangible benefits",
              "Direct costs",
              "Indirect benefits",
              "C", "Staff retraining and licensing fees are direct, measurable costs — actual expenditures required to implement the system, not benefits or qualitative outcomes."),

            Q("A company's new IT system is expected to improve customer satisfaction and staff morale. These outcomes are difficult to assign an exact monetary value. How are they classified in a cost-benefit analysis?",
              "Direct costs",
              "Tangible benefits",
              "Intangible benefits",
              "Sunk costs",
              "C", "Intangible benefits are real but cannot be precisely quantified in monetary terms — improved morale, brand reputation, or customer satisfaction still hold value but resist exact costing."),

            Q("Before carrying out a full cost-benefit analysis, an organisation assesses whether a new system is realistic given their budget, timeline, and technical capability. What is this assessment called?",
              "System design",
              "Feasibility study",
              "Acceptance testing",
              "Risk analysis",
              "B", "A feasibility study examines whether a proposed project is achievable within financial, technical, legal, and operational constraints before committing resources to full development."),

            Q("A business calculates that the total cost of a new system over 3 years is £120,000 and the total benefits are £90,000. What should the business conclude?",
              "The project is financially viable because benefits are close to costs",
              "The project produces a net loss and should be reconsidered or revised",
              "The project should proceed because costs will reduce in future years",
              "The payback period is 3 years so the project breaks even",
              "B", "When total costs exceed total benefits, the net result is a loss (£90,000 − £120,000 = −£30,000). The project is not financially justified without revising the plan."),

            Q("A manager preparing a cost-benefit analysis includes the cost of a feasibility study completed last year. Why should this cost be excluded?",
              "It is a future cost and should not be counted yet",
              "It is an intangible cost that cannot be measured",
              "It is a sunk cost — already spent and not recoverable regardless of the decision",
              "It represents an indirect benefit to the organisation",
              "C", "Sunk costs are past expenditures that cannot be recovered. Only future costs and benefits should be compared — including sunk costs distorts the decision-making analysis."),

            Q("Two proposed systems are compared using cost-benefit analysis. System A has a payback period of 18 months; System B has a payback period of 36 months. Assuming equal total benefits, which system is preferable on payback grounds?",
              "System B, because it generates benefits over a longer period",
              "System A, because a shorter payback period means faster recovery and lower financial risk",
              "Both are equal because benefits are the same",
              "Payback period alone is always irrelevant to the decision",
              "B", "A shorter payback period means the investment is recovered sooner, reducing financial exposure. System A recovers its cost in 18 months vs 36 months for System B, making it preferable on payback grounds.")
        };

        // ── Security ──────────────────────────────────────────────────────────

        private static List<GeneratedQuestion> SecurityPool() => new()
        {
            Q("A company's employees receive emails appearing to be from their bank, asking them to click a link and enter login credentials. What type of attack is this?",
              "Brute force attack",
              "Denial of Service (DoS) attack",
              "Phishing attack",
              "SQL injection attack",
              "C", "Phishing uses deceptive emails or websites that impersonate trusted organisations to trick users into revealing sensitive information such as passwords or account details."),

            Q("An organisation wants to ensure that physical theft of a server's hard drive would not expose readable data. Which security control achieves this?",
              "Multi-factor authentication",
              "A firewall",
              "Data encryption at rest",
              "Intrusion detection system",
              "C", "Encryption at rest converts stored data into an unreadable format requiring a decryption key. Even if physical media is stolen, the data cannot be read without the correct key."),

            Q("A web application is vulnerable because a malicious user types SQL commands into a login form and gains unauthorised database access. Which attack type is this?",
              "Cross-site scripting (XSS)",
              "SQL injection",
              "Man-in-the-middle attack",
              "Ransomware",
              "B", "SQL injection inserts malicious SQL code into unsanitised input fields, allowing attackers to manipulate database queries, bypass authentication, or extract sensitive data."),

            Q("A security team verifies user identity using both a password and a one-time code sent to their mobile phone. Which security control is this?",
              "Single sign-on (SSO)",
              "Role-based access control",
              "Multi-factor authentication (MFA)",
              "Biometric verification alone",
              "C", "MFA requires two or more distinct verification factors — something you know (password), something you have (phone/token), or something you are (biometric) — making unauthorised access significantly harder."),

            Q("An attacker floods a web server with millions of fake requests, causing it to crash and become unavailable to real users. Which attack type is this?",
              "Brute force attack",
              "Denial of Service (DoS) or Distributed Denial of Service (DDoS) attack",
              "Phishing attack",
              "Privilege escalation",
              "B", "A DoS/DDoS attack overwhelms a server with traffic, exhausting its resources so it cannot respond to legitimate requests. DDoS uses multiple compromised machines to amplify the attack."),

            Q("A company stores user passwords as plain text in its database. Why is this considered a critical security risk?",
              "Plain text passwords require more storage space",
              "If the database is breached, all passwords are immediately usable by attackers",
              "Plain text passwords slow down authentication",
              "Search engines can index plain text stored in databases",
              "B", "Storing plain-text passwords means a database breach instantly exposes all credentials. Passwords should be hashed and salted so that stolen hashes cannot easily be reversed."),

            Q("A network administrator installs a system that monitors all incoming and outgoing traffic and automatically blocks traffic matching known attack patterns. What is this system called?",
              "VPN (Virtual Private Network)",
              "Proxy server",
              "Intrusion Detection and Prevention System (IDPS)",
              "Load balancer",
              "C", "An IDPS monitors network traffic in real time, compares it against known attack signatures and behavioural baselines, and can automatically block or alert on suspicious activity."),

            Q("A developer wants to prevent cross-site scripting (XSS) attacks in a web application. Which practice is most effective?",
              "Using HTTPS instead of HTTP",
              "Sanitising and encoding all user-supplied input before rendering it in the browser",
              "Adding a CAPTCHA to all login forms",
              "Storing session tokens in cookies",
              "B", "XSS attacks inject malicious scripts into web pages. Sanitising and encoding user input ensures HTML or JavaScript characters in user data are treated as text, not executable code.")
        };

        // ── Programming / OOP / Algorithms ───────────────────────────────────

        private static List<GeneratedQuestion> ProgrammingPool() => new()
        {
            Q("A developer builds a class 'Vehicle' with shared properties like speed and fuel type, then creates subclasses 'Car' and 'Truck' that inherit these properties and add their own. Which OOP concept is demonstrated?",
              "Encapsulation",
              "Polymorphism",
              "Inheritance",
              "Abstraction",
              "C", "Inheritance allows a subclass to acquire properties and methods of a parent class, promoting code reuse. Car and Truck inherit from Vehicle while extending it with their own specific behaviours."),

            Q("A method called calculateArea() exists in both a Circle class and a Rectangle class but performs different calculations in each. Which OOP concept does this demonstrate?",
              "Encapsulation",
              "Inheritance",
              "Abstraction",
              "Polymorphism",
              "D", "Polymorphism allows the same method name to have different implementations depending on the object type. One interface (calculateArea) behaves differently based on which class's method is actually called."),

            Q("A banking application hides the internal balance field so it can only be changed through controlled deposit() or withdraw() methods. Which OOP concept is this?",
              "Inheritance",
              "Polymorphism",
              "Encapsulation",
              "Abstraction",
              "C", "Encapsulation bundles data with the methods that operate on it and restricts direct external access to internal state. This protects data integrity by forcing changes through controlled, validated methods."),

            Q("An algorithm processes a list of 1,000 items. When the list doubles to 2,000 items, processing time also roughly doubles. What is the algorithm's time complexity?",
              "O(1) — constant time",
              "O(n) — linear time",
              "O(n²) — quadratic time",
              "O(log n) — logarithmic time",
              "B", "If processing time scales proportionally with input size (doubling items doubles time), the algorithm has O(n) linear complexity — it must examine each item approximately once."),

            Q("A programmer needs to store a collection of student names and quickly determine whether a specific name exists. Which data structure provides the fastest average-case lookup?",
              "Array (sorted, with binary search)",
              "Linked list",
              "Hash set or hash table",
              "Binary search tree",
              "C", "A hash set provides O(1) average-case lookup because items are stored and retrieved by computed hash values, avoiding the O(log n) of binary search or O(n) of linear scan."),

            Q("A function calls itself with a progressively smaller version of the problem until it reaches a base case that stops further calls. What programming technique is this?",
              "Iteration using a loop",
              "Recursion",
              "Polymorphism",
              "Event-driven programming",
              "B", "Recursion is when a function calls itself with a reduced input until a base case is reached. Classic examples include factorial calculation, tree traversal, and merge sort."),

            Q("A team is debugging a sorting algorithm and discovers it works correctly for small lists but produces wrong results for lists larger than 100 items. What should they do first?",
              "Rewrite the entire algorithm from scratch",
              "Switch to a different programming language",
              "Trace through the algorithm with a boundary case — exactly 100 and 101 items — to identify the failure point",
              "Document it as a known limitation and move on",
              "C", "Systematic debugging at boundary conditions — testing inputs right at the edge where the problem appears — is the most efficient way to isolate the specific condition causing incorrect behaviour."),

            Q("A developer writes a function that accepts a Shape object and calls its draw() method, without knowing whether it is a Circle, Square, or Triangle at compile time. Which OOP principle enables this?",
              "Encapsulation — hiding the internal implementation",
              "Polymorphism — the correct draw() method is selected at runtime based on the actual object type",
              "Inheritance — Shape inherits from Circle",
              "Abstraction — the function itself does not exist at runtime",
              "B", "Runtime polymorphism allows a parent-type reference to call overridden methods defined in the actual subclass at execution time, enabling flexible and extensible code without tight coupling.")
        };

        // ── Systems Analysis / SDLC ───────────────────────────────────────────

        private static List<GeneratedQuestion> SystemsPool() => new()
        {
            Q("A business is experiencing delays because staff use paper forms that are manually re-entered into a computer. Which SDLC phase should be completed first to address this?",
              "Immediately design the new system screens",
              "Purchase new computers for all staff",
              "Investigate the current system to identify problems and gather requirements from stakeholders",
              "Deploy a replacement system as quickly as possible",
              "C", "The Analysis phase begins by thoroughly understanding the existing system and gathering stakeholder requirements before any design or development takes place — jumping to solutions without this causes rework."),

            Q("A project team conducts interviews, observations, and document analysis to understand how an existing system works and what problems users experience. Which SDLC activity is this?",
              "System design",
              "Fact-finding and requirements gathering",
              "Acceptance testing",
              "System maintenance",
              "B", "Fact-finding techniques — interviews, observation, questionnaires, document review — are used during Analysis to gather accurate information about the current system and user needs."),

            Q("A software team delivers working features every two weeks, reviews progress with the client, and adjusts plans based on feedback. Which development methodology are they using?",
              "Waterfall",
              "Spiral model",
              "Agile (Scrum/XP)",
              "Big-bang development",
              "C", "Agile methodologies use short iterative cycles (sprints) with regular client involvement and continuous adaptation, contrasting with the fixed sequential stages of Waterfall."),

            Q("A project team completes all development before showing the client any output, only to discover the requirements were fundamentally misunderstood. Which methodology would have caught this earlier?",
              "Waterfall — it enforces strict stage-by-stage development",
              "Agile — iterative delivery would have exposed misunderstandings after the first sprint",
              "SSADM — its diagrams prevent all requirement errors",
              "Spiral — it focuses on risk analysis over client feedback",
              "B", "Agile's iterative approach delivers working software to the client regularly, allowing misunderstandings to be caught and corrected after each short cycle rather than only at the end of full development."),

            Q("A company wants to replace its old system by running both old and new systems simultaneously for several weeks before fully switching over. Which changeover method is this?",
              "Direct (immediate) changeover",
              "Phased changeover",
              "Pilot changeover",
              "Parallel running",
              "D", "Parallel running operates both systems simultaneously, allowing output comparison and providing a safety net if the new system fails — it is the safest but most resource-intensive changeover method."),

            Q("A systems analyst evaluates whether a proposed new system is achievable within the organisation's budget and technical capabilities before committing to full development. Which SDLC activity is this?",
              "Acceptance testing",
              "System design",
              "Feasibility study",
              "Implementation planning",
              "C", "A feasibility study assesses whether a proposed system is viable across financial, technical, legal, and operational dimensions before resources are committed to full development."),

            Q("After a new system is deployed, users report a previously undetected bug and request an additional feature. Which SDLC phase does addressing these fall into?",
              "Analysis",
              "Design",
              "Testing",
              "Maintenance",
              "D", "The Maintenance phase follows deployment and covers corrective maintenance (bug fixes), adaptive maintenance (environment updates), and perfective maintenance (new features from user feedback)."),

            Q("At which SDLC stage would a team produce Data Flow Diagrams (DFDs) and Entity Relationship Diagrams (ERDs)?",
              "Implementation (coding)",
              "Testing",
              "Analysis and design",
              "Maintenance and review",
              "C", "DFDs and ERDs are modelling tools used during Analysis (to understand data flows and entity relationships) and Design (to specify system structure), before any code is written.")
        };

        // ── Project Management ────────────────────────────────────────────────

        private static List<GeneratedQuestion> ProjectPool() => new()
        {
            Q("A project manager identifies that a delay in completing the database design will delay every subsequent phase of the project. What is this sequence of dependent tasks called?",
              "A work breakdown structure",
              "A risk register",
              "The critical path",
              "A Gantt chart",
              "C", "The critical path is the longest chain of dependent tasks in a project — any delay on it directly delays project completion, making these tasks the highest priority to monitor and protect."),

            Q("A project team discovers midway through development that a key stakeholder was never consulted during requirements gathering and their needs were missed. Which practice would have prevented this?",
              "Creating a more detailed Gantt chart",
              "Performing a thorough stakeholder analysis at the start of the project",
              "Using Agile methodology instead of Waterfall",
              "Increasing the project budget",
              "B", "A stakeholder analysis identifies all parties with an interest in the project early on, ensuring their requirements and concerns are captured before development begins."),

            Q("A project manager creates a visual timeline showing all tasks, their durations, start/end dates, and dependencies between tasks. Which planning tool is this?",
              "Risk register",
              "SWOT analysis",
              "Gantt chart",
              "Feasibility study",
              "C", "A Gantt chart is a bar chart used in project management to display scheduled tasks against a timeline, showing durations, start/end dates, and task dependencies."),

            Q("A project team identifies that a key supplier might fail to deliver hardware on time, so they arrange a backup supplier. Which risk management strategy is this?",
              "Risk avoidance",
              "Risk acceptance",
              "Risk mitigation (contingency planning)",
              "Risk transfer",
              "C", "Risk mitigation involves taking proactive actions to reduce the likelihood or impact of a risk. A backup supplier is a contingency plan — a fallback if the primary risk event actually occurs."),

            Q("A project's scope has been clearly agreed, but the client keeps requesting additional features mid-project without adjusting the budget or timeline. What is this problem called?",
              "Feature creep",
              "Scope creep",
              "Resource conflict",
              "Requirement volatility",
              "B", "Scope creep occurs when the agreed project scope expands without corresponding adjustments to time, cost, or resources — typically through uncontrolled additional requirements from stakeholders."),

            Q("Near the end of a project, the team realises they will not meet the deadline. The project manager must choose between adding developers, reducing scope, or requesting an extension. Which project management concept governs this decision?",
              "Quality management",
              "The project management triangle — time, cost, and scope are interdependent constraints",
              "Risk assessment",
              "Stakeholder satisfaction measurement",
              "B", "The project management triangle shows that time, cost, and scope are linked — improving one typically requires a trade-off with the others. Reducing deadline pressure often means adding cost or cutting scope."),

            Q("A project team holds a meeting after completing a project to review what went well, what went wrong, and what to improve next time. What is this activity called?",
              "Sprint planning",
              "Acceptance testing review",
              "Post-implementation review or retrospective",
              "Stakeholder sign-off",
              "C", "A post-implementation review (or Agile retrospective) evaluates the completed project against its objectives, captures lessons learned, and identifies process improvements for future projects."),

            Q("A project manager needs to communicate progress to both technical developers and non-technical senior managers. Which approach is most appropriate?",
              "Provide the same detailed technical report to everyone",
              "Communicate only with the technical team and let them report upward",
              "Tailor the communication style and level of detail to each audience's needs",
              "Avoid written communication and rely solely on verbal updates",
              "C", "Effective project communication requires adapting language, format, and detail to each audience — technical staff need detailed specifications; senior managers need high-level summaries and business impact.")
        };

        // ── Web Development ───────────────────────────────────────────────────

        private static List<GeneratedQuestion> WebPool() => new()
        {
            Q("A developer wants to add a collapsible navigation menu that opens and closes when a button is clicked. Which technology should handle this behaviour?",
              "HTML — it defines the page structure",
              "CSS — it controls the visual styling",
              "JavaScript — it handles interactive behaviour and DOM events",
              "SQL — it manages the database",
              "C", "JavaScript handles client-side behaviour such as responding to user events (clicks, hovers), manipulating the DOM, and dynamically updating page content without a full page reload."),

            Q("A web page loads correctly on desktop but the layout breaks on mobile. Which CSS technique should be used to make the layout responsive?",
              "Adding more HTML heading tags",
              "Using JavaScript to detect screen size",
              "CSS media queries to apply different styles at different screen widths",
              "Increasing all font sizes",
              "C", "CSS media queries apply different style rules based on device characteristics (screen width, orientation), enabling layouts that adapt correctly to different screen sizes without JavaScript."),

            Q("A developer wants to apply a consistent visual style (font, colours, spacing) across all pages of a website efficiently. What is the best approach?",
              "Copy and paste style rules into every HTML file",
              "Use inline styles on each HTML element",
              "Link all pages to a single external CSS stylesheet",
              "Embed a style block inside each page's body",
              "C", "Linking all pages to one external CSS file means style changes only need to be made in one place, updating all pages instantly — far more efficient and maintainable than duplicating styles."),

            Q("A developer notices that a web form allows users to enter JavaScript code that then executes on other users' browsers when they view the page. Which vulnerability is this?",
              "SQL injection",
              "Cross-Site Scripting (XSS)",
              "CSRF (Cross-Site Request Forgery)",
              "Clickjacking",
              "B", "XSS occurs when user-supplied input is not sanitised and is rendered as executable JavaScript in the browser, potentially stealing session tokens or redirecting users to malicious sites."),

            Q("A website needs to process user data on the server, query a database, and return personalised content. Which technology handles this server-side logic?",
              "HTML — for page structure",
              "CSS — for styling and layout",
              "A server-side language such as Python, PHP, or C# (ASP.NET)",
              "Client-side cookies alone",
              "C", "Server-side languages process requests, query databases, apply business logic, and generate dynamic responses — client-side HTML and CSS cannot interact with a server database."),

            Q("A browser returns an error when the user tries to access a web page that no longer exists. Which HTTP status code indicates this?",
              "200 — OK",
              "301 — Moved Permanently",
              "404 — Not Found",
              "500 — Internal Server Error",
              "C", "HTTP 404 (Not Found) indicates the server could not find the requested resource at that URL. 200 means success, 301 is a redirect, and 500 indicates a server-side error."),

            Q("A user's browser caches an old version of a CSS file and continues to display outdated styling even after the developer updates it on the server. What is the most practical solution?",
              "Ask all users to reinstall their browsers",
              "Add a version query string to the CSS file URL (e.g., style.css?v=2) to force browsers to fetch the updated file",
              "Convert the website to use only inline styles",
              "Disable CSS until all users clear their cache manually",
              "B", "Adding a version parameter to the file URL (cache-busting) makes the browser treat it as a new resource, bypassing the cached version without requiring users to take any action."),

            Q("A web application stores sensitive session tokens in a cookie, but the tokens can be accessed by JavaScript running on the page. Which cookie attribute prevents this?",
              "SameSite=Strict",
              "Secure",
              "HttpOnly",
              "Domain",
              "C", "The HttpOnly attribute prevents client-side JavaScript from accessing the cookie, protecting session tokens from XSS attacks that attempt to steal credentials through injected scripts.")
        };

        // ── Generic (any topic) ───────────────────────────────────────────────

        private static List<GeneratedQuestion> GenericPool(string title) => new()
        {
            Q($"A student has just started studying '{title}' and wants to build a strong understanding from the beginning. Which approach is most effective?",
              "Read the material once quickly without taking notes",
              "Skip directly to the examples and ignore the theory sections",
              "Read actively, take structured notes on key definitions and concepts, and review them regularly",
              "Focus only on the topics most likely to appear in the next exam",
              "C", "Active reading with structured note-taking builds deeper understanding and aids long-term retention. Regular review reinforces learning far more effectively than a single passive read."),

            Q($"A student studying '{title}' encounters a concept they do not fully understand. What is the most productive immediate response?",
              "Skip the concept and move on, hoping it will not appear in an assessment",
              "Re-read only the sentence containing the concept until it feels familiar",
              "Break the concept down, find worked examples, and connect it to related ideas already understood",
              "Memorise the definition word-for-word without exploring the underlying meaning",
              "C", "Connecting new concepts to existing knowledge and working through examples builds genuine understanding. Memorising without comprehension leads to poor performance on application-based questions."),

            Q($"When preparing for an assessment on '{title}' with limited time, which revision strategy is most likely to be effective?",
              "Re-read all material from the beginning in strict order",
              "Prioritise high-mark topics, exam-likely content, and personal weak areas",
              "Create long summaries of every section regardless of importance",
              "Leave revision until the night before the exam",
              "B", "Strategic revision focuses effort on high-value content, areas with the most marks, and personal weaknesses — equal time on everything wastes limited hours on already-mastered material."),

            Q($"A student has read the material for '{title}' but cannot recall the main points the next day. Which technique would most improve retention?",
              "Re-reading the material again the same evening",
              "Highlighting all important sentences with a marker",
              "Using active recall — testing themselves from memory rather than re-reading",
              "Listening to audio recordings of the material",
              "C", "Active recall (self-testing from memory) is one of the most evidence-backed revision techniques. It strengthens retrieval pathways far more effectively than passive re-reading or highlighting."),

            Q($"A student understands individual concepts in '{title}' but struggles to see how they connect to each other. Which revision approach addresses this gap?",
              "Memorise more definitions and formulas",
              "Create a concept map linking related ideas and showing their relationships",
              "Focus only on the first and last sections of the material",
              "Re-read the material without additional annotation",
              "B", "Concept mapping forces identification of relationships between ideas, revealing gaps in understanding and building a holistic picture of the topic rather than a collection of isolated facts."),

            Q($"A lecturer explains a key idea from '{title}' using a realistic case study. Why is the case study approach particularly valuable for learning?",
              "It reduces the amount of theory students need to learn",
              "It shows how abstract concepts apply in realistic contexts, improving understanding and transfer of knowledge",
              "It is faster than covering theory in a lecture",
              "Stories are easier to memorise than definitions",
              "B", "Case studies ground abstract theory in realistic scenarios, helping students understand not just what a concept is, but how and why it is applied — which directly improves performance on scenario-based exam questions."),

            Q($"After completing a practice exercise on '{title}', a student gets several answers wrong. What is the most productive response?",
              "Repeat the exact same exercise until all answers are correct",
              "Move on without reviewing the incorrect answers",
              "Carefully review each wrong answer, understand why it was incorrect, and revisit the underlying concept",
              "Focus only on the questions answered correctly",
              "C", "Reviewing incorrect answers and understanding the reason for each mistake is the most valuable learning activity after practice — it directly targets knowledge gaps that need to be addressed."),

            Q($"A student wants to assess how well they really understand '{title}' before an exam. Which method gives the most accurate measure?",
              "Counting how many pages of notes they have written",
              "Estimating how confident they feel about the topic",
              "Attempting practice questions under exam conditions and honestly reviewing the results",
              "Re-reading the material and ticking off each section as covered",
              "C", "Attempting exam-style questions under realistic conditions is the most reliable indicator of actual understanding — confidence and note volume are poor proxies for genuine knowledge.")
        };

        // ── Factory helper ────────────────────────────────────────────────────

        private static GeneratedQuestion Q(
            string question, string a, string b, string c, string d,
            string correct, string feedback)
            => new GeneratedQuestion
            {
                Question      = question,
                OptionA       = a,
                OptionB       = b,
                OptionC       = c,
                OptionD       = d,
                CorrectAnswer = correct,
                Feedback      = feedback
            };
    }
}
