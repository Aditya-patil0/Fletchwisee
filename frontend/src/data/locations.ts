export interface CountryDialCode {
  iso: string;
  name: string;
  dial: string;
  flag: string;
  placeholder: string;
}

export const COUNTRY_DIAL_CODES: CountryDialCode[] = [
  { iso: 'IN', name: 'India', dial: '+91', flag: '🇮🇳', placeholder: '98490 12345' },
  { iso: 'US', name: 'United States', dial: '+1', flag: '🇺🇸', placeholder: '(415) 555-0192' },
  { iso: 'GB', name: 'United Kingdom', dial: '+44', flag: '🇬🇧', placeholder: '7700 900123' },
  { iso: 'AE', name: 'United Arab Emirates', dial: '+971', flag: '🇦🇪', placeholder: '50 123 4567' },
  { iso: 'SG', name: 'Singapore', dial: '+65', flag: '🇸🇬', placeholder: '8123 4567' },
  { iso: 'CA', name: 'Canada', dial: '+1', flag: '🇨🇦', placeholder: '(647) 555-0148' },
  { iso: 'AU', name: 'Australia', dial: '+61', flag: '🇦🇺', placeholder: '412 345 678' },
  { iso: 'DE', name: 'Germany', dial: '+49', flag: '🇩🇪', placeholder: '151 23456789' },
  { iso: 'FR', name: 'France', dial: '+33', flag: '🇫🇷', placeholder: '6 12 34 56 78' },
  { iso: 'NL', name: 'Netherlands', dial: '+31', flag: '🇳🇱', placeholder: '6 12345678' },
  { iso: 'IE', name: 'Ireland', dial: '+353', flag: '🇮🇪', placeholder: '85 123 4567' },
  { iso: 'CH', name: 'Switzerland', dial: '+41', flag: '🇨🇭', placeholder: '79 123 45 67' },
  { iso: 'SE', name: 'Sweden', dial: '+46', flag: '🇸🇪', placeholder: '70 123 45 67' },
  { iso: 'ES', name: 'Spain', dial: '+34', flag: '🇪🇸', placeholder: '612 34 56 78' },
  { iso: 'IT', name: 'Italy', dial: '+39', flag: '🇮🇹', placeholder: '312 345 6789' },
  { iso: 'JP', name: 'Japan', dial: '+81', flag: '🇯🇵', placeholder: '90-1234-5678' },
  { iso: 'KR', name: 'South Korea', dial: '+82', flag: '🇰🇷', placeholder: '10-1234-5678' },
  { iso: 'NZ', name: 'New Zealand', dial: '+64', flag: '🇳🇿', placeholder: '21 123 4567' },
  { iso: 'MY', name: 'Malaysia', dial: '+60', flag: '🇲🇾', placeholder: '12-345 6789' },
  { iso: 'ID', name: 'Indonesia', dial: '+62', flag: '🇮🇩', placeholder: '812-3456-7890' },
  { iso: 'PH', name: 'Philippines', dial: '+63', flag: '🇵🇭', placeholder: '917 123 4567' },
  { iso: 'TH', name: 'Thailand', dial: '+66', flag: '🇹🇭', placeholder: '81 234 5678' },
  { iso: 'VN', name: 'Vietnam', dial: '+84', flag: '🇻🇳', placeholder: '91 234 56 78' },
  { iso: 'SA', name: 'Saudi Arabia', dial: '+966', flag: '🇸🇦', placeholder: '50 123 4567' },
  { iso: 'QA', name: 'Qatar', dial: '+974', flag: '🇶🇦', placeholder: '5512 3456' },
  { iso: 'ZA', name: 'South Africa', dial: '+27', flag: '🇿🇦', placeholder: '71 234 5678' },
  { iso: 'NG', name: 'Nigeria', dial: '+234', flag: '🇳🇬', placeholder: '802 123 4567' },
  { iso: 'KE', name: 'Kenya', dial: '+254', flag: '🇰🇪', placeholder: '712 345678' },
  { iso: 'BR', name: 'Brazil', dial: '+55', flag: '🇧🇷', placeholder: '11 91234-5678' },
  { iso: 'MX', name: 'Mexico', dial: '+52', flag: '🇲🇽', placeholder: '55 1234 5678' },
  { iso: 'PL', name: 'Poland', dial: '+48', flag: '🇵🇱', placeholder: '512 345 678' },
  { iso: 'PT', name: 'Portugal', dial: '+351', flag: '🇵🇹', placeholder: '912 345 678' },
  { iso: 'NO', name: 'Norway', dial: '+47', flag: '🇳🇴', placeholder: '412 34 567' },
  { iso: 'DK', name: 'Denmark', dial: '+45', flag: '🇩🇰', placeholder: '20 12 34 56' },
  { iso: 'FI', name: 'Finland', dial: '+358', flag: '🇫🇮', placeholder: '41 2345678' },
  { iso: 'IL', name: 'Israel', dial: '+972', flag: '🇮🇱', placeholder: '50-123-4567' },
  { iso: 'TR', name: 'Turkey', dial: '+90', flag: '🇹🇷', placeholder: '532 123 45 67' },
  { iso: 'PK', name: 'Pakistan', dial: '+92', flag: '🇵🇰', placeholder: '300 1234567' },
  { iso: 'BD', name: 'Bangladesh', dial: '+880', flag: '🇧🇩', placeholder: '1711-123456' },
  { iso: 'LK', name: 'Sri Lanka', dial: '+94', flag: '🇱🇰', placeholder: '71 234 5678' },
  { iso: 'NP', name: 'Nepal', dial: '+977', flag: '🇳🇵', placeholder: '984-1234567' },
];

export interface CityOption {
  id: string;
  name: string;
  district?: string;
  state: string;
  country: string;
  kind?: 'City' | 'Town' | 'District' | 'State';
}

export const INDIAN_STATES: string[] = [
  'Andhra Pradesh',
  'Arunachal Pradesh',
  'Assam',
  'Bihar',
  'Chandigarh',
  'Chhattisgarh',
  'Delhi',
  'Goa',
  'Gujarat',
  'Haryana',
  'Himachal Pradesh',
  'Jammu and Kashmir',
  'Jharkhand',
  'Karnataka',
  'Kerala',
  'Ladakh',
  'Madhya Pradesh',
  'Maharashtra',
  'Manipur',
  'Meghalaya',
  'Mizoram',
  'Nagaland',
  'Odisha',
  'Puducherry',
  'Punjab',
  'Rajasthan',
  'Sikkim',
  'Tamil Nadu',
  'Telangana',
  'Tripura',
  'Uttar Pradesh',
  'Uttarakhand',
  'West Bengal',
];

export function formatCityValue(city: CityOption): string {
  const parts: string[] = [city.name];
  if (city.district && city.district.toLowerCase() !== city.name.toLowerCase()) {
    parts.push(city.district);
  }
  if (
    city.state &&
    city.state.toLowerCase() !== city.name.toLowerCase() &&
    city.state.toLowerCase() !== (city.district || '').toLowerCase()
  ) {
    parts.push(city.state);
  }
  return parts.join(', ');
}

export function formatCitySubtitle(city: CityOption): string {
  const parts: string[] = [];
  if (city.district && city.district.toLowerCase() !== city.name.toLowerCase()) {
    parts.push(`${city.district} District`);
  }
  if (city.state && city.state.toLowerCase() !== city.name.toLowerCase()) {
    parts.push(city.state);
  }
  if (city.country) {
    parts.push(city.country);
  }
  return parts.join(', ');
}

// Comprehensive built-in index: Major hubs + ALL Maharashtra districts & major talukas + Pan-India cities/districts + Global tech hubs
export const POPULAR_CITIES: CityOption[] = [
  // Top Indian Tech Hubs
  { id: 'in-hyd', name: 'Hyderabad', district: 'Hyderabad', state: 'Telangana', country: 'India', kind: 'City' },
  { id: 'in-blr', name: 'Bengaluru', district: 'Bengaluru Urban', state: 'Karnataka', country: 'India', kind: 'City' },
  { id: 'in-bom', name: 'Mumbai', district: 'Mumbai', state: 'Maharashtra', country: 'India', kind: 'City' },
  { id: 'in-pnq', name: 'Pune', district: 'Pune', state: 'Maharashtra', country: 'India', kind: 'City' },
  { id: 'in-del', name: 'New Delhi', district: 'New Delhi', state: 'Delhi', country: 'India', kind: 'City' },
  { id: 'in-ggn', name: 'Gurugram', district: 'Gurugram', state: 'Haryana', country: 'India', kind: 'City' },
  { id: 'in-noi', name: 'Noida', district: 'Gautam Buddha Nagar', state: 'Uttar Pradesh', country: 'India', kind: 'City' },
  { id: 'in-maa', name: 'Chennai', district: 'Chennai', state: 'Tamil Nadu', country: 'India', kind: 'City' },
  { id: 'in-ccu', name: 'Kolkata', district: 'Kolkata', state: 'West Bengal', country: 'India', kind: 'City' },
  { id: 'in-amd', name: 'Ahmedabad', district: 'Ahmedabad', state: 'Gujarat', country: 'India', kind: 'City' },

  // All Maharashtra Districts & Notable Cities/Towns
  { id: 'mh-navi', name: 'Navi Mumbai', district: 'Thane', state: 'Maharashtra', country: 'India', kind: 'City' },
  { id: 'mh-tha', name: 'Thane', district: 'Thane', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-pcmc', name: 'Pimpri-Chinchwad', district: 'Pune', state: 'Maharashtra', country: 'India', kind: 'City' },
  { id: 'mh-nag', name: 'Nagpur', district: 'Nagpur', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-nsk', name: 'Nashik', district: 'Nashik', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-csn', name: 'Chhatrapati Sambhajinagar', district: 'Chhatrapati Sambhajinagar', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-aur', name: 'Aurangabad', district: 'Chhatrapati Sambhajinagar', state: 'Maharashtra', country: 'India', kind: 'City' },
  { id: 'mh-slp', name: 'Solapur', district: 'Solapur', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-klp', name: 'Kolhapur', district: 'Kolhapur', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-str', name: 'Satara', district: 'Satara', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-sgl', name: 'Sangli', district: 'Sangli', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-mrj', name: 'Miraj', district: 'Sangli', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-isl', name: 'Islampur', district: 'Sangli', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-krd', name: 'Karad', district: 'Satara', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-ich', name: 'Ichalkaranji', district: 'Kolhapur', state: 'Maharashtra', country: 'India', kind: 'City' },
  { id: 'mh-brm', name: 'Baramati', district: 'Pune', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-shr', name: 'Shirur', district: 'Pune', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-lnv', name: 'Lonavala', district: 'Pune', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-ahn', name: 'Ahilyanagar', district: 'Ahilyanagar', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-amd', name: 'Ahmednagar', district: 'Ahilyanagar', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-sgn', name: 'Sangamner', district: 'Ahilyanagar', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-jlg', name: 'Jalgaon', district: 'Jalgaon', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-bhs', name: 'Bhusawal', district: 'Jalgaon', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-dhl', name: 'Dhule', district: 'Dhule', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-ndb', name: 'Nandurbar', district: 'Nandurbar', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-amr', name: 'Amravati', district: 'Amravati', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-akl', name: 'Akola', district: 'Akola', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-wsh', name: 'Washim', district: 'Washim', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-bld', name: 'Buldhana', district: 'Buldhana', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-yvt', name: 'Yavatmal', district: 'Yavatmal', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-wrd', name: 'Wardha', district: 'Wardha', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-bhd', name: 'Bhandara', district: 'Bhandara', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-gnd', name: 'Gondia', district: 'Gondia', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-chd', name: 'Chandrapur', district: 'Chandrapur', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-gdc', name: 'Gadchiroli', district: 'Gadchiroli', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-ltr', name: 'Latur', district: 'Latur', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-nnd', name: 'Nanded', district: 'Nanded', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-prb', name: 'Parbhani', district: 'Parbhani', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-hng', name: 'Hingoli', district: 'Hingoli', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-bed', name: 'Beed', district: 'Beed', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-dhr', name: 'Dharashiv', district: 'Dharashiv', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-osm', name: 'Osmanabad', district: 'Dharashiv', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-jln', name: 'Jalna', district: 'Jalna', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-rtn', name: 'Ratnagiri', district: 'Ratnagiri', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-chp', name: 'Chiplun', district: 'Ratnagiri', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-snd', name: 'Sindhudurg', district: 'Sindhudurg', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-kdl', name: 'Kudal', district: 'Sindhudurg', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-rgd', name: 'Raigad', district: 'Raigad', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-alb', name: 'Alibag', district: 'Raigad', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-pnv', name: 'Panvel', district: 'Raigad', state: 'Maharashtra', country: 'India', kind: 'City' },
  { id: 'mh-plg', name: 'Palghar', district: 'Palghar', state: 'Maharashtra', country: 'India', kind: 'District' },
  { id: 'mh-vsv', name: 'Vasai-Virar', district: 'Palghar', state: 'Maharashtra', country: 'India', kind: 'City' },
  { id: 'mh-kly', name: 'Kalyan-Dombivli', district: 'Thane', state: 'Maharashtra', country: 'India', kind: 'City' },
  { id: 'mh-mlg', name: 'Malegaon', district: 'Nashik', state: 'Maharashtra', country: 'India', kind: 'City' },
  { id: 'mh-pnd', name: 'Pandharpur', district: 'Solapur', state: 'Maharashtra', country: 'India', kind: 'Town' },
  { id: 'mh-brs', name: 'Barshi', district: 'Solapur', state: 'Maharashtra', country: 'India', kind: 'Town' },

  // Major Pan-India Cities & Districts
  { id: 'in-jai', name: 'Jaipur', district: 'Jaipur', state: 'Rajasthan', country: 'India', kind: 'City' },
  { id: 'in-udr', name: 'Udaipur', district: 'Udaipur', state: 'Rajasthan', country: 'India', kind: 'District' },
  { id: 'in-jdh', name: 'Jodhpur', district: 'Jodhpur', state: 'Rajasthan', country: 'India', kind: 'District' },
  { id: 'in-kta', name: 'Kota', district: 'Kota', state: 'Rajasthan', country: 'India', kind: 'District' },
  { id: 'in-cok', name: 'Kochi', district: 'Ernakulam', state: 'Kerala', country: 'India', kind: 'City' },
  { id: 'in-trv', name: 'Thiruvananthapuram', district: 'Thiruvananthapuram', state: 'Kerala', country: 'India', kind: 'City' },
  { id: 'in-ccj', name: 'Kozhikode', district: 'Kozhikode', state: 'Kerala', country: 'India', kind: 'District' },
  { id: 'in-cjb', name: 'Coimbatore', district: 'Coimbatore', state: 'Tamil Nadu', country: 'India', kind: 'City' },
  { id: 'in-ixm', name: 'Madurai', district: 'Madurai', state: 'Tamil Nadu', country: 'India', kind: 'District' },
  { id: 'in-trz', name: 'Tiruchirappalli', district: 'Tiruchirappalli', state: 'Tamil Nadu', country: 'India', kind: 'District' },
  { id: 'in-slm', name: 'Salem', district: 'Salem', state: 'Tamil Nadu', country: 'India', kind: 'District' },
  { id: 'in-vlr', name: 'Vellore', district: 'Vellore', state: 'Tamil Nadu', country: 'India', kind: 'District' },
  { id: 'in-idr', name: 'Indore', district: 'Indore', state: 'Madhya Pradesh', country: 'India', kind: 'City' },
  { id: 'in-bho', name: 'Bhopal', district: 'Bhopal', state: 'Madhya Pradesh', country: 'India', kind: 'City' },
  { id: 'in-gwl', name: 'Gwalior', district: 'Gwalior', state: 'Madhya Pradesh', country: 'India', kind: 'District' },
  { id: 'in-jlr', name: 'Jabalpur', district: 'Jabalpur', state: 'Madhya Pradesh', country: 'India', kind: 'District' },
  { id: 'in-st', name: 'Surat', district: 'Surat', state: 'Gujarat', country: 'India', kind: 'City' },
  { id: 'in-bdq', name: 'Vadodara', district: 'Vadodara', state: 'Gujarat', country: 'India', kind: 'City' },
  { id: 'in-raj', name: 'Rajkot', district: 'Rajkot', state: 'Gujarat', country: 'India', kind: 'District' },
  { id: 'in-gnr', name: 'Gandhinagar', district: 'Gandhinagar', state: 'Gujarat', country: 'India', kind: 'District' },
  { id: 'in-vtz', name: 'Visakhapatnam', district: 'Visakhapatnam', state: 'Andhra Pradesh', country: 'India', kind: 'City' },
  { id: 'in-vja', name: 'Vijayawada', district: 'NTR', state: 'Andhra Pradesh', country: 'India', kind: 'City' },
  { id: 'in-tir', name: 'Tirupati', district: 'Tirupati', state: 'Andhra Pradesh', country: 'India', kind: 'District' },
  { id: 'in-gnt', name: 'Guntur', district: 'Guntur', state: 'Andhra Pradesh', country: 'India', kind: 'District' },
  { id: 'in-wgl', name: 'Warangal', district: 'Warangal', state: 'Telangana', country: 'India', kind: 'District' },
  { id: 'in-mys', name: 'Mysuru', district: 'Mysuru', state: 'Karnataka', country: 'India', kind: 'District' },
  { id: 'in-ixe', name: 'Mangaluru', district: 'Dakshina Kannada', state: 'Karnataka', country: 'India', kind: 'City' },
  { id: 'in-udp', name: 'Udupi', district: 'Udupi', state: 'Karnataka', country: 'India', kind: 'District' },
  { id: 'in-hbx', name: 'Hubballi-Dharwad', district: 'Dharwad', state: 'Karnataka', country: 'India', kind: 'City' },
  { id: 'in-bgm', name: 'Belagavi', district: 'Belagavi', state: 'Karnataka', country: 'India', kind: 'District' },
  { id: 'in-ixc', name: 'Chandigarh', district: 'Chandigarh', state: 'Chandigarh', country: 'India', kind: 'City' },
  { id: 'in-mhl', name: 'Mohali', district: 'SAS Nagar', state: 'Punjab', country: 'India', kind: 'City' },
  { id: 'in-ldh', name: 'Ludhiana', district: 'Ludhiana', state: 'Punjab', country: 'India', kind: 'District' },
  { id: 'in-atq', name: 'Amritsar', district: 'Amritsar', state: 'Punjab', country: 'India', kind: 'District' },
  { id: 'in-lko', name: 'Lucknow', district: 'Lucknow', state: 'Uttar Pradesh', country: 'India', kind: 'City' },
  { id: 'in-knu', name: 'Kanpur', district: 'Kanpur Nagar', state: 'Uttar Pradesh', country: 'India', kind: 'District' },
  { id: 'in-vns', name: 'Varanasi', district: 'Varanasi', state: 'Uttar Pradesh', country: 'India', kind: 'District' },
  { id: 'in-agr', name: 'Agra', district: 'Agra', state: 'Uttar Pradesh', country: 'India', kind: 'District' },
  { id: 'in-prg', name: 'Prayagraj', district: 'Prayagraj', state: 'Uttar Pradesh', country: 'India', kind: 'District' },
  { id: 'in-bbi', name: 'Bhubaneswar', district: 'Khordha', state: 'Odisha', country: 'India', kind: 'City' },
  { id: 'in-pat', name: 'Patna', district: 'Patna', state: 'Bihar', country: 'India', kind: 'City' },
  { id: 'in-ixr', name: 'Ranchi', district: 'Ranchi', state: 'Jharkhand', country: 'India', kind: 'City' },
  { id: 'in-rpr', name: 'Raipur', district: 'Raipur', state: 'Chhattisgarh', country: 'India', kind: 'City' },
  { id: 'in-gau', name: 'Guwahati', district: 'Kamrup Metropolitan', state: 'Assam', country: 'India', kind: 'City' },
  { id: 'in-ded', name: 'Dehradun', district: 'Dehradun', state: 'Uttarakhand', country: 'India', kind: 'District' },
  { id: 'in-pnj', name: 'Panaji', district: 'North Goa', state: 'Goa', country: 'India', kind: 'City' },
  { id: 'in-mrg', name: 'Margao', district: 'South Goa', state: 'Goa', country: 'India', kind: 'Town' },

  // Global Tech Hubs
  { id: 'us-sf', name: 'San Francisco', district: 'San Francisco', state: 'California', country: 'United States', kind: 'City' },
  { id: 'us-nyc', name: 'New York', district: 'New York', state: 'New York', country: 'United States', kind: 'City' },
  { id: 'us-sea', name: 'Seattle', district: 'King County', state: 'Washington', country: 'United States', kind: 'City' },
  { id: 'us-aus', name: 'Austin', district: 'Travis County', state: 'Texas', country: 'United States', kind: 'City' },
  { id: 'gb-lon', name: 'London', state: 'England', country: 'United Kingdom', kind: 'City' },
  { id: 'ae-dxb', name: 'Dubai', state: 'Dubai', country: 'United Arab Emirates', kind: 'City' },
  { id: 'sg-sg', name: 'Singapore', state: 'Singapore', country: 'Singapore', kind: 'City' },
  { id: 'ca-tor', name: 'Toronto', state: 'Ontario', country: 'Canada', kind: 'City' },
  { id: 'de-ber', name: 'Berlin', state: 'Berlin', country: 'Germany', kind: 'City' },
  { id: 'nl-ams', name: 'Amsterdam', state: 'North Holland', country: 'Netherlands', kind: 'City' },
  { id: 'au-syd', name: 'Sydney', state: 'New South Wales', country: 'Australia', kind: 'City' },
  { id: 'ie-dub', name: 'Dublin', state: 'Leinster', country: 'Ireland', kind: 'City' },
];

interface PhotonFeature {
  properties?: {
    osm_id?: number;
    name?: string;
    city?: string;
    county?: string;
    district?: string;
    state?: string;
    country?: string;
    osm_value?: string;
  };
}

interface PhotonResponse {
  features?: PhotonFeature[];
}

interface OpenMeteoGeoResult {
  id: number;
  name: string;
  admin1?: string;
  admin2?: string;
  country?: string;
}

interface OpenMeteoGeoResponse {
  results?: OpenMeteoGeoResult[];
}

/**
 * Hierarchical search across towns, cities, districts, and states worldwide.
 * Prioritizes exact city/town/district matches (especially across India & Maharashtra)
 * and queries OpenStreetMap Photon + Open-Meteo for every village, taluka, and district globally.
 *
 * PRIVACY: from 2 characters on, the typed text is sent to those two outside services.
 * If they fail, the built-in city list is still searched.
 */
export async function searchCitiesGlobal(
  query: string,
  signal?: AbortSignal
): Promise<CityOption[]> {
  const cleaned = query.trim();
  if (!cleaned) {
    return POPULAR_CITIES.slice(0, 14);
  }

  const lower = cleaned.toLowerCase();

  // Score local matches: exact name > startsWith name > district match > state match > substring
  const scoredLocal = POPULAR_CITIES.map((c) => {
    const n = c.name.toLowerCase();
    const d = (c.district || '').toLowerCase();
    const s = c.state.toLowerCase();
    const co = c.country.toLowerCase();

    let score = 0;
    if (n === lower) score = 100;
    else if (n.startsWith(lower)) score = 85;
    else if (d === lower) score = 80;
    else if (d.startsWith(lower)) score = 70;
    else if (s === lower) score = 60;
    else if (s.startsWith(lower)) score = 50;
    else if (n.includes(lower)) score = 45;
    else if (d.includes(lower)) score = 35;
    else if (s.includes(lower) || co.includes(lower)) score = 20;

    return { city: c, score };
  })
    .filter((entry) => entry.score > 0)
    .sort((a, b) => b.score - a.score)
    .map((entry) => entry.city);

  if (cleaned.length < 2) {
    return scoredLocal.slice(0, 15);
  }

  const remoteResults: CityOption[] = [];

  // 1. Query Photon (OpenStreetMap) — indexes villages, towns, talukas, districts & states worldwide
  try {
    const photonUrl = `https://photon.komoot.io/api/?q=${encodeURIComponent(
      cleaned
    )}&limit=16&lang=en`;
    const res = await fetch(photonUrl, { signal });
    if (res.ok) {
      const data = (await res.json()) as PhotonResponse;
      for (const feat of data.features ?? []) {
        const p = feat.properties;
        if (!p?.name) continue;
        const allowed = ['city', 'town', 'village', 'suburb', 'hamlet', 'county', 'district', 'state', 'municipality', 'locality', 'administrative'];
        if (p.osm_value && !allowed.includes(p.osm_value)) continue;

        const kind: CityOption['kind'] =
          p.osm_value === 'state'
            ? 'State'
            : p.osm_value === 'county' || p.osm_value === 'district'
              ? 'District'
              : p.osm_value === 'town' || p.osm_value === 'village' || p.osm_value === 'hamlet'
                ? 'Town'
                : 'City';

        remoteResults.push({
          id: `osm-${p.osm_id ?? p.name}-${p.state ?? ''}-${p.county ?? ''}`,
          name: p.name,
          district: p.county || p.district || undefined,
          state: p.state || '',
          country: p.country || '',
          kind,
        });
      }
    }
  } catch {
    // Fall through to Open-Meteo or local index
  }

  // 2. Fallback / supplement with Open-Meteo GeoNames if Photon returned few items
  if (remoteResults.length < 4) {
    try {
      const geoUrl = `https://geocoding-api.open-meteo.com/v1/search?name=${encodeURIComponent(
        cleaned
      )}&count=15&language=en&format=json`;
      const res = await fetch(geoUrl, { signal });
      if (res.ok) {
        const data = (await res.json()) as OpenMeteoGeoResponse;
        for (const item of data.results ?? []) {
          remoteResults.push({
            id: `geo-${item.id}`,
            name: item.name,
            district: item.admin2 || undefined,
            state: item.admin1 || '',
            country: item.country || '',
            kind: 'City',
          });
        }
      }
    } catch {
      // Ignore network errors cleanly
    }
  }

  // Deduplicate cleanly while prioritizing local precision + exact Indian/global results
  const seen = new Set<string>();
  const merged: CityOption[] = [];

  for (const item of [...scoredLocal, ...remoteResults]) {
    // By what the list shows: the same city comes with its district from one source and without it from another.
    const key = `${formatCityValue(item)}|${formatCitySubtitle(item)}`.toLowerCase();
    if (seen.has(key)) continue;
    seen.add(key);
    merged.push(item);
    if (merged.length >= 20) break;
  }

  return merged;
}
